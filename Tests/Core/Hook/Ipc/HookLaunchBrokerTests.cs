using Lertaro.Core.Hook.Ipc;
using Lertaro.Core.Wire;

namespace Lertaro.Core.Tests.Hook.Ipc;

[TestClass]
public sealed class HookLaunchBrokerTests
{
    private static readonly PipeResponse Launched = new() { Kind = PipeResponseKind.HookLaunched, Pid = Environment.ProcessId };
    private static readonly PipeResponse Timeout = new() { Kind = PipeResponseKind.Error, IsTransportError = true, Message = "Timed out" };
    // The response from a standard user's session on the existing service.
    private static readonly PipeResponse Refused = new()
    {
        Kind = PipeResponseKind.Error,
        Message = "The session's user is not an administrator, so an elevated launch was refused (session 3)."
    };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task WarmStart_UsesTheSettingOnce(bool elevated)
    {
        var service = new ServiceReplies(Launched);
        Assert.IsTrue(await service.LaunchAsync(elevated));
        CollectionAssert.AreEqual(new[] { elevated }, service.Requests);
    }

    [TestMethod]
    public async Task RestartAfterCleanExit_ServiceBecomesReadyDuringRetry_StillRequestsHigh()
    {
        var service = new ServiceReplies(Timeout, Launched);
        Assert.IsTrue(await service.LaunchAsync(true));
        CollectionAssert.AreEqual(new[] { true, true }, service.Requests);
    }

    [TestMethod]
    public async Task SignIn_ServiceStillStarting_BacksOffAndResumesAtHigh()
    {
        var service = new ServiceReplies(Timeout, Timeout, Launched);
        Assert.IsFalse(await service.LaunchAsync(true));
        CollectionAssert.AreEqual(new[] { true, true }, service.Requests);
        Assert.IsTrue(await service.LaunchAsync(true));
        CollectionAssert.AreEqual(new[] { true, true, true }, service.Requests);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task StandardUser_OnlyFallsBackAfterAnExplicitRefusal(bool cold)
    {
        var service = cold ? new ServiceReplies(Timeout, Refused, Launched) : new ServiceReplies(Refused, Launched);
        Assert.IsTrue(await service.LaunchAsync(true));
        CollectionAssert.AreEqual(cold ? new[] { true, true, false } : new[] { true, false }, service.Requests);
    }

    [TestMethod]
    public async Task OtherServiceErrors_DoNotDowngrade()
    {
        var service = new ServiceReplies(new PipeResponse { Kind = PipeResponseKind.Error, Message = "The service is stopping." });
        Assert.IsFalse(await service.LaunchAsync(true));
        CollectionAssert.AreEqual(new[] { true }, service.Requests);
    }

    [TestMethod]
    public async Task CancelledConnect_DoesNotRetry()
    {
        using var cancellation = new CancellationTokenSource();
        var requests = 0;
        using var hook = await HookLaunchBroker.LaunchAsync(true, (_, _) =>
        {
            requests++;
            cancellation.Cancel();
            return Task.FromResult(Timeout);
        }, cancellation.Token);
        Assert.IsNull(hook);
        Assert.AreEqual(1, requests);
    }

    // Exercise the production request and response codecs without starting a real hook.
    private sealed class ServiceReplies(params PipeResponse[] replies)
    {
        public List<bool> Requests { get; } = [];

        public async Task<bool> LaunchAsync(bool elevated)
        {
            using var hook = await HookLaunchBroker.LaunchAsync(elevated, SendAsync, default);
            return hook?.Id == Environment.ProcessId;
        }

        private async Task<PipeResponse> SendAsync(SearchRequestMessage request, CancellationToken token)
        {
            using var stream = new MemoryStream();
            await SearchRequestBinarySerializer.WriteSearchRequestAsync(stream, request, token);
            stream.Position = 0;
            var received = await SearchRequestBinarySerializer.ReadSearchRequestAsync(stream, token);
            Requests.Add(received.RequestElevation);
            var reply = replies[Requests.Count - 1];
            if (reply.IsTransportError) return reply;
            stream.SetLength(0);
            await PipeResponseBinarySerializer.WriteAsync(stream, reply, token);
            stream.Position = 0;
            return await PipeResponseBinarySerializer.ReadAsync(stream, token);
        }
    }
}
