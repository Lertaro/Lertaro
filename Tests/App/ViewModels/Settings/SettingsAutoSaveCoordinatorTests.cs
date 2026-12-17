using Lertaro.App.ViewModels.Settings;

namespace Lertaro.App.Tests.ViewModels.Settings;

[TestClass]
public sealed class SettingsAutoSaveCoordinatorTests
{
    [TestMethod]
    public async Task NotifyChanged_DebouncesRapidEditsIntoSingleSave()
    {
        var saveCount = 0;
        var savedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var coordinator = new SettingsAutoSaveCoordinator(
            TimeSpan.FromMilliseconds(40),
            () => true,
            () =>
            {
                Interlocked.Increment(ref saveCount);
                savedTcs.TrySetResult(true);
                return Task.FromResult(true);
            });

        coordinator.NotifyChanged();
        coordinator.NotifyChanged();
        coordinator.NotifyChanged();

        var completed = await Task.WhenAny(savedTcs.Task, Task.Delay(2000));
        Assert.AreSame(savedTcs.Task, completed);
        await Task.Delay(60);
        Assert.AreEqual(1, saveCount);
        Assert.AreEqual(SettingsAutoSaveStatus.Saved, coordinator.Status);
        Assert.IsFalse(coordinator.HasPendingChanges);
    }

    [TestMethod]
    public async Task NotifyChanged_WhenValidationBlocks_DefersUntilRetryIfBlocked()
    {
        var canSave = false;
        var saveCount = 0;
        var savedTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var coordinator = new SettingsAutoSaveCoordinator(
            TimeSpan.FromMilliseconds(15),
            () => canSave,
            () =>
            {
                Interlocked.Increment(ref saveCount);
                savedTcs.TrySetResult(true);
                return Task.FromResult(true);
            });

        coordinator.NotifyChanged();

        Assert.AreEqual(SettingsAutoSaveStatus.Blocked, coordinator.Status);
        Assert.IsTrue(coordinator.HasPendingChanges);
        Assert.AreEqual(0, saveCount);

        canSave = true;
        coordinator.RetryIfBlocked();

        var completed = await Task.WhenAny(savedTcs.Task, Task.Delay(2000));
        Assert.AreSame(savedTcs.Task, completed);
        Assert.AreEqual(1, saveCount);
        Assert.AreEqual(SettingsAutoSaveStatus.Saved, coordinator.Status);
    }

    [TestMethod]
    public async Task FlushAsync_ImmediatelyPersistsPendingChanges()
    {
        var saveCount = 0;
        using var coordinator = new SettingsAutoSaveCoordinator(
            TimeSpan.FromSeconds(10),
            () => true,
            () =>
            {
                Interlocked.Increment(ref saveCount);
                return Task.FromResult(true);
            });

        coordinator.NotifyChanged();
        Assert.AreEqual(0, saveCount);

        var ok = await coordinator.FlushAsync();

        Assert.IsTrue(ok);
        Assert.AreEqual(1, saveCount);
        Assert.IsFalse(coordinator.HasPendingChanges);
    }
}
