using System.IO;
using Lertaro.PluginSdk.Abstractions;
using Lertaro.PluginSdk.Abstractions.Plugins;
using Lertaro.PluginSdk.Abstractions.Plugins.WindowAdapters;
using Lertaro.PluginSdk.Services;

namespace Lertaro.Plugins.CoreExtensions.Providers.InstantAnswers;

public sealed class CommandQuickNavigationProvider : IQuickNavigationProvider
{
    internal const string IconPath = "M3 5h18v14H3V5zm2 2v10h14V7H5zm2 2 3 3-3 3V9zm5 6h5v-2h-5v2z";

    private readonly Action<string> _prompt;
    private readonly Func<string, bool> _directoryExists;
    public CommandQuickNavigationProvider() : this(Prompt, Directory.Exists) { }
    internal CommandQuickNavigationProvider(Action<string> prompt, Func<string, bool> directoryExists)
    {
        _prompt = prompt;
        _directoryExists = directoryExists;
    }
    public string GroupName => TranslationService.Get("Command_Name");
    internal static bool HasDirectoryContext(ISearchResult result) =>
        !result.IsFileDialogContext && !result.IsFallbackDirectory && result.IsDir &&
        !string.IsNullOrWhiteSpace(result.ContextDirectory) && Path.IsPathFullyQualified(result.ContextDirectory);

    public bool CanProvide(ISearchResult result) => CommandSettings.ShowInQuickNav && HasDirectoryContext(result);

    public IEnumerable<DynamicMenuItem> GetMenuItems(ISearchResult result, IntPtr hMenu)
    {
        if (hMenu != IntPtr.Zero || !CanProvide(result)) yield break;
        var directory = result.ContextDirectory;
        if (!_directoryExists(directory)) yield break;
        yield return new DynamicMenuItem
        {
            Text = TranslationService.Get("Command_RunHere"),
            IconPathData = IconPath,
            OnExecute = () => _prompt(directory)
        };
    }

    internal static void Prompt(string directory)
        => Prompt(directory, CommandSettings.Run);

    internal static void Prompt(string directory, Action<string, string, bool, bool, string?> run)
    {
        var shell = CommandSettings.ShellField();
        shell.DefaultValue = CommandSettings.Shell;
        var values = PluginPromptService.Prompt(TranslationService.Get("Command_RunHere") + " — " + directory,
            new PluginConfigField[]
            {
                new() { Key = "Command", LabelKey = "Command_Input", DescriptionKey = "Command_InputDesc", FieldType = ConfigFieldType.Text, DefaultValue = "" },
                shell,
                new() { Key = "Admin", LabelKey = "Command_RunAsAdmin", FieldType = ConfigFieldType.Boolean, DefaultValue = false }
            });
        if (values == null) return;
        var command = values.GetValueOrDefault("Command") as string ?? "";
        var selectedShell = values.GetValueOrDefault("CommandShell") as string ?? CommandSettings.Shell;
        var admin = values.GetValueOrDefault("Admin") is true;
        var trimmed = command.Trim();
        if (trimmed.StartsWith('#') || trimmed.StartsWith('$'))
        {
            admin = trimmed[0] == '#';
            command = trimmed[1..].Trim();
        }
        run(command, selectedShell, admin, true, directory);
    }

    public void ExecuteCommand(ISearchResult result, uint commandId, IntPtr ownerHwnd) { }
    public void ClearSession() { }
}
