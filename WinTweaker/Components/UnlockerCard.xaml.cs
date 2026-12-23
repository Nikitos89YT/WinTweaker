using System.Windows;
using System.Windows.Controls;

namespace WinTweaker.Components;

public partial class UnlockerCard : UserControl
{
    public UnlockerCard() => InitializeComponent();

    public string Title
    {
        get => TitleText.Text;
        set => TitleText.Text = value;
    }

    public string Description
    {
        get => DescriptionText.Text;
        set => DescriptionText.Text = value;
    }

    public string Glyph
    {
        get => GlyphText.Text;
        set => GlyphText.Text = value;
    }

    internal void SetState(bool? restricted, bool taskManager, string? error)
    {
        (string state, string glyph, string brush) = restricted switch
        {
            true => ("Ограничено", "\uE7BA", "WarningBrush"),
            false => ("Без запрета", "\uE73E", "SuccessBrush"),
            null => ("Недоступно", "\uE946", "NeutralBrush")
        };
        StatusText.Text = state;
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, brush);
        StateGlyph.Text = glyph;
        ToolTip = error;
        bool lockTest = taskManager && restricted == false;
        ActionButton.Content = restricted == true ? "Восстановить" : lockTest ? "Тест блокировки" : "Проверить";
        ActionButton.ToolTip = lockTest ? "Ограничит доступ до ручного восстановления" : null;
        ActionButton.SetResourceReference(StyleProperty, lockTest ? "DangerButton" :
            restricted == true ? "PrimaryButton" : "ActionButtonStyle");
    }

    public event RoutedEventHandler? ActionClicked;
    private void ActionButton_Click(object sender, RoutedEventArgs e) => ActionClicked?.Invoke(this, e);
}
