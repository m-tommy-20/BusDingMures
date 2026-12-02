namespace BusPing.Components;

/// <summary>
/// A small tinted pill used for states such as "On trip", "Inbound" or
/// "Waiting". Set <see cref="Tone"/> to Neutral, Success, Info, Warning or
/// Danger.
/// </summary>
public partial class StatusChip : ContentView
{
    public static readonly BindableProperty TextProperty = BindableProperty.Create(
        nameof(Text), typeof(string), typeof(StatusChip), string.Empty);

    public static readonly BindableProperty ToneProperty = BindableProperty.Create(
        nameof(Tone), typeof(string), typeof(StatusChip), "Neutral");

    public StatusChip()
    {
        InitializeComponent();
    }

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string Tone
    {
        get => (string)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }
}
