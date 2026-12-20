using System.Diagnostics;
using Lertaro.Core.Services.HookLaunch;
using Lertaro.Core.Services.Search;
using Lertaro.Core.Wire;

namespace Lertaro.Core.Hook.Ipc;

// Only the service launches the hook. A null result lets HookIpcClient.RunLoop retry with backoff.
internal sealed class HookLaunchBroker : IDisposable
{
    private readonly SearchService _searchService = new();

    public Task<Process?> LaunchAsync(CancellationToken token) =>
        LaunchAsync(UserSettings.Load().RequestElevatedHook, _searchService.SendPipeCommandAsync, token);

    internal static async Task<Process?> LaunchAsync(bool elevated,
        Func<SearchRequestMessage, CancellationToken, Task<PipeResponse>> send, CancellationToken token)
    {
        try
        {
            var request = SearchPipeClient.HookLaunchRequest(elevated);
            var response = await send(request, token).ConfigureAwait(false);
            // After clean exit or at sign-in, the first connect can time out just before the
            // service starts. Keep the second attempt at the requested level, then back off.
            if (elevated && response.IsTransportError && !token.IsCancellationRequested)
                response = await send(request, token).ConfigureAwait(false);

            // Only an explicit refusal from the service warrants a session-level hook.
            var fallback = elevated && !response.IsTransportError && response.Kind == PipeResponseKind.Error
                && response.Message?.StartsWith(SessionProcessLauncher.ElevationRefused, StringComparison.Ordinal) == true;
            if (fallback && !token.IsCancellationRequested)
            {
                Logger.Log($"[HookIpcClient] Elevated hook launch declined ({response.Message}); asking for an unelevated hook.", LogLevel.Debug);
                response = await send(SearchPipeClient.HookLaunchRequest(false), token).ConfigureAwait(false);
            }

            if (response.Kind != PipeResponseKind.HookLaunched)
            {
                var level = ServicePipeReadinessGate.Instance.IsColdStart(Environment.TickCount64)
                    ? LogLevel.Debug
                    : LogLevel.Warn;
                Logger.Log($"[HookIpcClient] Hook launch failed: {response.Message}", level);
                return null;
            }

            var hook = Process.GetProcessById(response.Pid);
            if (fallback)
                Logger.Log($"[HookIpcClient] Hook launched unelevated (PID {hook.Id}) -- hotkeys over elevated windows stay out of reach.", LogLevel.Info);
            return hook;
        }
        catch (Exception ex)
        {
            Logger.Log($"[HookIpcClient] Service hook-launch request failed: {ex.Message}", LogLevel.Warn);
            return null;
        }
    }

    public void Dispose() => _searchService.Dispose();
}
