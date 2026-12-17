using System.Globalization;
using Lertaro.PluginSdk.Services;

namespace Lertaro.App.Views.Controls.Dialogs;

// Settings and theme initialization may be the failure being reported. Use platform controls and
// embedded translations directly so displaying or copying the error never loads settings/plugins.
internal sealed class StartupErrorDialog : Form
{
    internal StartupErrorDialog(string message)
    {
        Text = "Lertaro";
        ClientSize = new Size(560, 300);
        MinimumSize = new Size(400, 220);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ShowInTaskbar = true;
        MinimizeBox = false;
        MaximizeBox = false;
        TopMost = true;
        Padding = new Padding(12);

        var translations = TranslationService.LoadEmbeddedTranslations(typeof(StartupErrorDialog).Assembly, "en-US", "App");
        foreach (var pair in TranslationService.LoadEmbeddedTranslations(typeof(StartupErrorDialog).Assembly,
            CultureInfo.CurrentUICulture.Name, "App"))
            translations[pair.Key] = pair.Value;

        var copyText = translations.GetValueOrDefault("Common_CopyError", "[Common_CopyError]");
        var copy = new Button
        {
            Name = "CopyError", Text = copyText, AccessibleName = copyText,
            AutoSize = true, Dock = DockStyle.Left, TabIndex = 1
        };
        var ok = new Button
        {
            Text = translations.GetValueOrDefault("Common_OK", "[Common_OK]"),
            Dock = DockStyle.Right, DialogResult = DialogResult.OK, TabIndex = 0
        };
        var buttons = new Panel { Dock = DockStyle.Bottom, Height = 40, Padding = new Padding(0, 8, 0, 0) };
        buttons.Controls.Add(copy);
        buttons.Controls.Add(ok);
        Controls.Add(new TextBox
        {
            Text = message, Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical, TabIndex = 2
        });
        Controls.Add(buttons);
        AcceptButton = ok;
        CancelButton = ok;

        copy.Click += (_, _) =>
        {
            try
            {
                Clipboard.SetDataObject($"{Text}{Environment.NewLine}{message}", copy: true, retryTimes: 5, retryDelay: 50);
                copy.Text = copyText;
            }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                // Keep the original error visible if another application owns the clipboard.
                copy.Text = ex.Message;
            }
        };
    }

    internal static void Show(string message)
    {
        using var dialog = new StartupErrorDialog(message);
        dialog.ShowDialog();
    }
}
