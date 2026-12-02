namespace BusPing.Components;

public partial class SectionHeader : ContentView
{
    public static readonly BindableProperty TitleProperty = BindableProperty.Create(
        nameof(Title), typeof(string), typeof(SectionHeader), string.Empty);

    public static readonly BindableProperty SubtitleProperty = BindableProperty.Create(
        nameof(Subtitle), typeof(string), typeof(SectionHeader), string.Empty,
        propertyChanged: OnSubtitleChanged);

    public static readonly BindableProperty HasSubtitleProperty = BindableProperty.Create(
        nameof(HasSubtitle), typeof(bool), typeof(SectionHeader), false);

    public SectionHeader()
    {
        InitializeComponent();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public bool HasSubtitle
    {
        get => (bool)GetValue(HasSubtitleProperty);
        set => SetValue(HasSubtitleProperty, value);
    }

    private static void OnSubtitleChanged(BindableObject bindable, object oldValue, object newValue) =>
        ((SectionHeader)bindable).HasSubtitle = !string.IsNullOrWhiteSpace(newValue as string);
}
