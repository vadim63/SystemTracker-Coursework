using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SystemTracker.Infrastructure;

public static class InputMask
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.RegisterAttached(
        "Kind", typeof(string), typeof(InputMask), new PropertyMetadata(null, OnKindChanged));

    public static string? GetKind(DependencyObject d) => (string?)d.GetValue(KindProperty);
    public static void SetKind(DependencyObject d, string? value) => d.SetValue(KindProperty, value);

    private static readonly Regex Digits = new(@"^[0-9]*$", RegexOptions.Compiled);
    private static readonly Regex DecimalText = new(@"^[0-9]*([.,][0-9]*)?$", RegexOptions.Compiled);

    private static void OnKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox box) return;
        box.PreviewTextInput -= OnPreviewTextInput;
        DataObject.RemovePastingHandler(box, OnPaste);
        if (e.NewValue is null) return;
        box.PreviewTextInput += OnPreviewTextInput;
        DataObject.AddPastingHandler(box, OnPaste);
        InputMethod.SetIsInputMethodEnabled(box, false);
    }

    private static bool Allowed(TextBox box, string inserted)
    {
        var text = box.Text.Remove(box.SelectionStart, box.SelectionLength).Insert(box.SelectionStart, inserted);
        return (GetKind(box) == "decimal" ? DecimalText : Digits).IsMatch(text);
    }

    private static void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is TextBox box && !Allowed(box, e.Text)) e.Handled = true;
    }

    private static void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (sender is not TextBox box) return;
        var text = e.SourceDataObject.GetData(DataFormats.UnicodeText) as string;
        if (text is null || !Allowed(box, text.Trim())) e.CancelCommand();
    }
}
