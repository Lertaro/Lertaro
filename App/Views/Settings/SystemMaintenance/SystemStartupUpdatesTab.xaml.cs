using System.Windows.Navigation;
using Lertaro.App.Helpers;

namespace Lertaro.App.Views.Settings.SystemMaintenance;

public partial class SystemStartupUpdatesTab : System.Windows.Controls.UserControl
{
    public SystemStartupUpdatesTab() => InitializeComponent();

    private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        UrlLauncher.Open(e.Uri.AbsoluteUri);
        e.Handled = true;
    }
}
