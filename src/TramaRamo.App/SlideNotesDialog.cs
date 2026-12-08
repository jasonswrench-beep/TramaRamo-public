using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml;

namespace TramaRamo.App;

public sealed class SlideNotesDialog : Window
{
    public TextBox NotesInput { get; } = new()
    {
        AcceptsReturn = true,
        AcceptsTab = true,
        TextWrapping = TextWrapping.Wrap,
        MinHeight = 210,
        MaxLength = 32768,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    public TextBlock ValidationText { get; } = new LiveTextBlock()
    {
        Foreground = Brushes.Firebrick,
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 10, 0, 4)
    };
    public Button ApplyButton { get; } = new()
    {
        Content = "Apply slide notes",
        IsDefault = true,
        Padding = new Thickness(14, 8, 14, 8)
    };
    public string? SlideNotes { get; private set; }

    public SlideNotesDialog(string slideName, string notes)
    {
        Title = "Edit slide notes";
        Width = 620; Height = 500; MinWidth = 460; MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        NotesInput.Text = notes;
        AutomationProperties.SetName(NotesInput, $"Notes for {slideName}");
        AutomationProperties.SetHelpText(NotesInput, "Plain slide notes, limited to 32,768 characters and 128 KiB of UTF-8 text.");
        AutomationProperties.SetHelpText(ValidationText, "Slide notes validation"); // not Name: a live region is announced by its name, which must stay its text
        AutomationProperties.SetLiveSetting(ValidationText, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(ApplyButton, "Apply plain slide notes");

        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Edit slide notes", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock
        {
            Text = $"{slideName}\nThis changes only the selected slide's existing plain notes. Rich notes, player transcripts and other slide data stay unchanged.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 12)
        });
        body.Children.Add(NotesInput);
        body.Children.Add(new TextBlock
        {
            Text = "32,768 characters / 128 KiB UTF-8 maximum",
            Foreground = Brushes.DimGray,
            FontSize = 10,
            Margin = new Thickness(0, 5, 0, 0)
        });
        body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        ApplyButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; };
        buttons.Children.Add(ApplyButton); body.Children.Add(buttons);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    public bool TryAccept()
    {
        try
        {
            if (NotesInput.Text.Length > 32768 || Encoding.UTF8.GetByteCount(NotesInput.Text) > 131072)
                throw new ArgumentException("Slide notes can contain up to 32,768 characters and 128 KiB of UTF-8 text.");
            XmlConvert.VerifyXmlChars(NotesInput.Text);
            SlideNotes = NotesInput.Text; ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or XmlException)
        {
            SlideNotes = null; ValidationText.Text = error.Message; return false;
        }
    }
}
