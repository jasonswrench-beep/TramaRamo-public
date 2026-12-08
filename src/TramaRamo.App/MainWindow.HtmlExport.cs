using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Button? _htmlExportButton;
    private Button HtmlExportButton
    {
        get
        {
            if (_htmlExportButton != null) return _htmlExportButton;
            _htmlExportButton = new Button { Name = "HtmlExportButton", Content = "HTML export…", IsEnabled = false, Padding = new Thickness(10, 7, 10, 7) };
            AutomationProperties.SetName(_htmlExportButton, "Export accessible HTML to new local folders");
            AutomationProperties.SetHelpText(_htmlExportButton, "Choose regular slides and required descriptions, then write verified static and optional progressive-player folders. Existing folders are never replaced and nothing is launched or published.");
            _htmlExportButton.Click += HtmlExport_Click;
            if (ReportButton.Parent is Panel row)
            {
                var index = row.Children.IndexOf(ReportButton);
                row.Children.Insert(index < 0 ? row.Children.Count : index, _htmlExportButton);
            }
            RegisterName(_htmlExportButton.Name, _htmlExportButton);
            return _htmlExportButton;
        }
    }

    private void HtmlExport_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || !ResolveDrafts()) return;
        var dialog = new AccessibleHtmlExportDialog(_project) { Owner = this };
        dialog.ShowDialog();
        if (dialog.CompletedStaticDirectory != null)
            SetStatus(dialog.CompletedScormArchive != null
                ? "Created and independently verified local accessible HTML plus a resume-aware SCORM archive. Nothing was launched, uploaded or published."
                : dialog.CompletedPlayerDirectory == null
                    ? "Created and independently verified a new local accessible HTML folder. Nothing was launched or published."
                    : "Created and independently verified new local static and progressive accessible HTML folders. Nothing was launched or published.");
    }
}
