using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class ProjectMetadataDialog : Window
{
    public TextBox TitleInput { get; } = new() { MaxLength = 255 };
    public TextBox AuthorInput { get; } = new() { MaxLength = 255 };
    public TextBlock ValidationText { get; } = new LiveTextBlock()
    { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public Button ApplyButton { get; } = new()
    { Content = "Apply course metadata", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
    public StoryProjectMetadata? Metadata { get; private set; }
    private readonly string _metadataPartName;

    public ProjectMetadataDialog(StoryProjectMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        _metadataPartName = metadata.MetadataPartName;
        Title = "Course metadata"; Width = 540; Height = 430; MinWidth = 430; MinHeight = 370;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        TitleInput.Text = metadata.Title; AuthorInput.Text = metadata.Author;
        AutomationProperties.SetName(TitleInput, "Stored course title");
        AutomationProperties.SetHelpText(TitleInput, "Required course title, up to 255 characters without control characters.");
        AutomationProperties.SetName(AuthorInput, "Stored course author (optional)");
        AutomationProperties.SetHelpText(AuthorInput, "Updates the paired project author and core-properties creator together. Leave blank to clear both.");
        AutomationProperties.SetHelpText(ValidationText, "Course metadata validation"); // not Name: a live region is announced by its name, which must stay its text
        AutomationProperties.SetLiveSetting(ValidationText, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(ApplyButton, "Apply stored course title and author");
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Course metadata", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock
        {
            Text = "Edit the stored course title and author. Save a copy writes these changes to a separate project file.",
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 10)
        });
        void Field(string label, TextBox input)
        {
            body.Children.Add(new Label { Content = label, Target = input, Padding = new Thickness(0, 8, 0, 4) });
            body.Children.Add(input);
        }
        Field("Course _title", TitleInput); Field("_Author (optional)", AuthorInput);
        body.Children.Add(new TextBlock
        {
            Text = "The project filename and publishing/player titles have separate settings.",
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DimGray, Margin = new Thickness(0, 10, 0, 0)
        });
        body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        ApplyButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; };
        buttons.Children.Add(ApplyButton); body.Children.Add(buttons);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Loaded += (_, _) => { TitleInput.Focus(); TitleInput.SelectAll(); };
    }

    public bool TryAccept()
    {
        try
        {
            var options = new StoryNewProjectOptions { Title = TitleInput.Text, Author = AuthorInput.Text };
            options.Validate();
            Metadata = new(options.Title.Trim(), options.Author.Trim(), _metadataPartName);
            ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or System.Xml.XmlException)
        { Metadata = null; ValidationText.Text = error.Message; return false; }
    }
}
