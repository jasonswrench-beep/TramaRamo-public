using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using TramaRamo.Core;

namespace TramaRamo.App;

public sealed class NewLayerDialog : Window
{
    public TextBox NameInput { get; } = new() { Text = "New layer" };
    public ComboBox LayoutInput { get; } = new() { DisplayMemberPath = "DisplayName" };
    public TextBox DurationInput { get; } = new() { Text = "5" };
    public CheckBox HideBaseInput { get; } = new() { Content = "Hide objects on the base slide" };
    public CheckBox HideOthersInput { get; } = new() { Content = "Hide other slide layers", IsChecked = true };
    public CheckBox HideEndInput { get; } = new() { Content = "Hide when the layer timeline finishes" };
    public CheckBox PauseInput { get; } = new() { Content = "Pause the base slide timeline" };
    public CheckBox ModalInput { get; } = new() { Content = "Prevent clicks on other layers during playback" };
    public TextBlock ValidationText { get; } = new LiveTextBlock() { Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) };
    public Button CreateButton { get; } = new() { Content = "Create layer", IsDefault = true, Padding = new Thickness(14, 8, 14, 8) };
    public StoryNewLayerOptions? Options { get; private set; }

    public NewLayerDialog(IReadOnlyList<StoryBlankSlideLayout> layouts)
    {
        Title = "New layer"; Width = 520; Height = 600; MinWidth = 460; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = new SolidColorBrush(Color.FromRgb(247, 245, 239));
        LayoutInput.ItemsSource = layouts; LayoutInput.SelectedIndex = layouts.Count == 0 ? -1 : 0;
        var body = new StackPanel { Margin = new Thickness(24) };
        body.Children.Add(new TextBlock { Text = "Add a slide layer", FontSize = 22, FontWeight = FontWeights.SemiBold });
        body.Children.Add(new TextBlock { Text = "Create a blank layer, then add its text, shapes and other content.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 12) });
        void Field(string label, Control input)
        { AutomationProperties.SetName(input, label); body.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 4) }); body.Children.Add(input); }
        Field("Layer name", NameInput); Field("Blank feedback layout", LayoutInput); Field("Timeline duration (seconds)", DurationInput);
        foreach (var option in new[] { HideOthersInput, HideBaseInput, HideEndInput, PauseInput, ModalInput }) { option.Margin = new Thickness(0, 8, 0, 0); body.Children.Add(option); }
        body.Children.Add(ValidationText);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 10, 0) });
        CreateButton.Click += (_, _) => { if (TryAccept() && IsVisible) DialogResult = true; }; buttons.Children.Add(CreateButton); body.Children.Add(buttons);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    public bool TryAccept()
    {
        try
        {
            var name = NameInput.Text.Trim(); System.Xml.XmlConvert.VerifyXmlChars(name);
            if (name.Length is < 1 or > 255 || name.Any(char.IsControl)) throw new ArgumentException("Enter a layer name from 1 to 255 characters without control characters.");
            if (LayoutInput.SelectedItem is not StoryBlankSlideLayout layout) throw new ArgumentException("This project needs a supported empty feedback layout before a layer can be added.");
            if (!decimal.TryParse(DurationInput.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out var seconds) || seconds is < 0.001m or > 86400m || seconds * 1000 != decimal.Truncate(seconds * 1000))
                throw new ArgumentException("Enter a duration from 0.001 to 86400 seconds, with at most three decimal places.");
            Options = new() { Name = name, LayoutId = layout.Id, DurationMilliseconds = (int)(seconds * 1000), HideBaseObjects = HideBaseInput.IsChecked == true,
                HideOtherLayers = HideOthersInput.IsChecked == true, HideWhenFinished = HideEndInput.IsChecked == true, PauseBaseTimeline = PauseInput.IsChecked == true, PreventBackgroundInteraction = ModalInput.IsChecked == true };
            ValidationText.Text = ""; return true;
        }
        catch (Exception error) when (error is ArgumentException or System.Xml.XmlException) { Options = null; ValidationText.Text = error.Message; return false; }
    }
}
