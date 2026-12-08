using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class DiagnosticsDialog : Window
{
    private readonly StoryDiagnosticsTextDocument _document;
    private readonly Action<string> _copyText;
    private readonly Func<StoryDiagnosticsTextDocument, string?> _pickDestination;
    private readonly Func<StoryDiagnosticsTextDocument, string, StoryDiagnosticsTextWriteResult> _writeDocument;
    public TextBlock SummaryText { get; } = new() { TextWrapping = TextWrapping.Wrap };
    public TextBox ReportText { get; } = new() { IsReadOnly = true, AcceptsReturn = true,
        AcceptsTab = false, TextWrapping = TextWrapping.NoWrap, MinHeight = 300,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = new Thickness(10) };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick,
        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    public Button CopyButton { get; } = new() { Content = "Copy diagnostics", IsDefault = true,
        Padding = new Thickness(14, 8, 14, 8) };
    public Button SaveButton { get; } = new() { Content = "Save report…",
        Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) };

    public DiagnosticsDialog(StoryDiagnosticsTextDocument document, Action<string>? copyText = null,
        Func<StoryDiagnosticsTextDocument, string?>? pickDestination = null,
        Func<StoryDiagnosticsTextDocument, string, StoryDiagnosticsTextWriteResult>? writeDocument = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var bytes = new UTF8Encoding(false, true).GetBytes(document.Text);
        if (string.IsNullOrEmpty(document.Text) || document.Text[0] == '\uFEFF'
            || document.Text.Contains('\r') || !document.Text.EndsWith('\n')
            || document.Utf8Size != bytes.LongLength || !Sha256(document.Utf8Sha256)
            || document.Utf8Sha256 != Convert.ToHexString(SHA256.HashData(bytes))
            || !Sha256(document.ReportEvidenceSha256))
            throw new InvalidDataException("Choose a complete rendered diagnostics document.");
        _document = document; _copyText = copyText ?? (text => Clipboard.SetText(text));
        _pickDestination = pickDestination ?? PickDestination;
        _writeDocument = writeDocument ?? StoryDiagnosticsTextWriter.WriteFresh;
        Title = "TramaRamo diagnostics"; Width = 820; Height = 680; MinWidth = 600; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        SummaryText.Text = $"Read-only evidence | UTF-8 bytes: {document.Utf8Size:N0} | Text SHA-256: {document.Utf8Sha256}";
        ReportText.Text = document.Text;
        AutomationProperties.SetName(SummaryText, "Diagnostics rendering evidence");
        AutomationProperties.SetName(ReportText, "Read-only TramaRamo diagnostics report");
        AutomationProperties.SetHelpText(ReportText, "Exact in-memory diagnostics text. No project or recovery data is changed.");
        AutomationProperties.SetHelpText(ValidationText, "Diagnostics copy status"); // not Name: a live region is announced by its name, which must stay its text
        AutomationProperties.SetLiveSetting(ValidationText, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(CopyButton, "Copy exact diagnostics text");
        AutomationProperties.SetName(SaveButton, "Save exact diagnostics report to a new text file");
        AutomationProperties.SetHelpText(SaveButton,
            "Choose a new local .txt file. Existing files are never replaced, and the report is not opened or uploaded.");

        var body = new Grid { Margin = new Thickness(24) };
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new StackPanel();
        heading.Children.Add(new TextBlock { Text = "Diagnostics report", FontSize = 22, FontWeight = FontWeights.SemiBold });
        heading.Children.Add(new TextBlock { Text = "This view is generated only when requested. Viewing and copying do not repair, delete, restore, open, save, or publish data. Save report writes only a new local text file that is not opened or uploaded.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 6) });
        heading.Children.Add(SummaryText); Grid.SetRow(heading, 0); body.Children.Add(heading);
        ReportText.Margin = new Thickness(0, 12, 0, 0); Grid.SetRow(ReportText, 1); body.Children.Add(ReportText);
        var footer = new StackPanel(); footer.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var close = new Button { Content = "Close", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) };
        buttons.Children.Add(close); SaveButton.Click += (_, _) => TrySave(); buttons.Children.Add(SaveButton);
        CopyButton.Click += (_, _) => TryCopy(); buttons.Children.Add(CopyButton);
        footer.Children.Add(buttons); Grid.SetRow(footer, 2); body.Children.Add(footer); Content = body;
    }

    private static string? PickDestination(StoryDiagnosticsTextDocument document)
    {
        var picker = new SaveFileDialog
        {
            Title = "Save diagnostics report as a new local text file",
            Filter = "Text report (*.txt)|*.txt",
            DefaultExt = ".txt",
            AddExtension = true,
            OverwritePrompt = false,
            FileName = "TramaRamo diagnostics.txt"
        };
        return picker.ShowDialog() == true ? picker.FileName : null;
    }

    public bool TryCopy()
    {
        try
        {
            _copyText(_document.Text); ValidationText.Foreground = Brushes.DarkGreen;
            ValidationText.Text = "Copied the exact rendered diagnostics text."; return true;
        }
        catch (Exception error)
        {
            ValidationText.Foreground = Brushes.Firebrick;
            ValidationText.Text = "Could not copy diagnostics: " + error.Message; return false;
        }
    }

    public bool TrySave()
    {
        try
        {
            var destination = _pickDestination(_document);
            if (string.IsNullOrWhiteSpace(destination))
            {
                ValidationText.Foreground = Brushes.DarkSlateGray;
                ValidationText.Text = "Save canceled. Nothing was written."; return false;
            }
            var result = _writeDocument(_document, destination);
            if (result.Size != _document.Utf8Size || result.Sha256 != _document.Utf8Sha256
                || result.ReportEvidenceSha256 != _document.ReportEvidenceSha256
                || !Path.GetFullPath(result.DestinationPath).Equals(Path.GetFullPath(destination),
                    OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("The saved diagnostics result did not retain the exact rendered evidence.");
            ValidationText.Foreground = Brushes.DarkGreen;
            ValidationText.Text = "Saved the exact diagnostics report to a new local file: "
                + result.DestinationPath; return true;
        }
        catch (Exception error)
        {
            ValidationText.Foreground = Brushes.Firebrick;
            ValidationText.Text = "Could not save diagnostics: " + error.Message; return false;
        }
    }

    private static bool Sha256(string value) => value is { Length: 64 }
        && value.All(character => character is >= '0' and <= '9' or >= 'A' and <= 'F');
}
