using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TramaRamo.App;

public partial class MainWindow
{
    private Button? _previewSessionButton;
    private Button PreviewSessionButton
    {
        get
        {
            if (_previewSessionButton != null) return _previewSessionButton;
            _previewSessionButton = new Button { Name = "PreviewSessionButton", Content = "Preview", IsEnabled = false, Padding = new Thickness(10, 7, 10, 7) };
            AutomationProperties.SetName(_previewSessionButton, "Open independent read-only preview");
            _previewSessionButton.Click += PreviewSession_Click;
            if (ReportButton.Parent is Panel row)
            {
                var index = row.Children.IndexOf(ReportButton);
                row.Children.Insert(index < 0 ? row.Children.Count : index, _previewSessionButton);
            }
            RegisterName(_previewSessionButton.Name, _previewSessionButton);
            return _previewSessionButton;
        }
    }

    private void PreviewSession_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _project == null || _slide == null || !ResolveDrafts()) return;
        var window = new PreviewSessionWindow(_project, _slide) { Owner = this };
        window.Show();
        SetStatus("Opened an independent preview session. Mapped relative timeline-end navigation requires explicit opt-in; only displayed accessible closed object Number actions can change transient values. Stored project data remains unchanged.");
    }
}
