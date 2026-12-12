using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace BrainSimulator.Modules;

public partial class ModuleInterpretDlg : ModuleBaseDlg
{
    public ModuleInterpretDlg() => InitializeComponent();

    // Enter interprets the sentence (relationships, [a->b->c], explain one that was not understood);
    // the reply goes to Answer and each stage's results to Details.
    private void EnglishInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Remember(EnglishInput.Text);
        Interpret(EnglishInput.Text);
    }

    private void Interpret(string input)
    {
        var module = (ModuleInterpret)ParentModule;
        Output.Text = module.Input(input, rememberUnknownWords: true);
        Answer.Text = module.Answer;
        ShowYesNo(module.AsksYesOrNo);
    }

    // A yes/no question is answered with one click (typing yes or no still works). The input box
    // keeps the sentence the question is about.
    private void YesClick(object sender, RoutedEventArgs e) => Interpret("yes");
    private void NoClick(object sender, RoutedEventArgs e) => Interpret("no");

    private void ShowYesNo(bool show)
    {
        YesNoButtons.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) EnglishInput.Focus(); // back to typing, not left on a button that has gone
    }

    // Inputs entered this session, newest first; historyIndex is the one shown (-1: none, the text being typed).
    private readonly List<string> history = new();
    private int historyIndex = -1;

    private void Remember(string input)
    {
        historyIndex = -1;
        if (string.IsNullOrWhiteSpace(input)) return;
        history.Remove(input);  // entered again: it moves to the front
        history.Insert(0, input);
    }

    // Down arrow shows the previous input, then earlier ones, cycling back to the newest; Up goes the
    // other way. The caret goes to the end, ready to edit or press Enter.
    private void EnglishInputPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (history.Count == 0 || e.Key != Key.Down && e.Key != Key.Up) return;
        e.Handled = true;
        // The input just entered stays in the box, so the entry equal to what is shown is skipped:
        // otherwise the first press would show the same text again.
        for (int tries = 0; tries < history.Count; tries++)
        {
            historyIndex = e.Key == Key.Down
                ? (historyIndex + 1) % history.Count
                : historyIndex <= 0 ? history.Count - 1 : historyIndex - 1;
            if (history[historyIndex] != EnglishInput.Text) break;
        }
        EnglishInput.Text = history[historyIndex];
        EnglishInput.CaretIndex = EnglishInput.Text.Length;
    }

    // Ctrl + mouse wheel changes the font size of the input, answer and details (useful for demos),
    // remembered with the dialog's other settings.
    private void DialogMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
        e.Handled = true;  // zoom, don't scroll
        double size = EnglishInput.FontSize + (e.Delta > 0 ? 1 : -1);
        if (size < 6) return;
        SetTextSize(size);
        ParentModule?.SetSavedDlgAttribute("fontSize", size.ToString(CultureInfo.InvariantCulture));
    }

    private void DialogLoaded(object sender, RoutedEventArgs e)
    {
        if (double.TryParse(ParentModule?.GetSavedDlgAttribute("fontSize"), NumberStyles.Float, CultureInfo.InvariantCulture, out double size) && size >= 6)
            SetTextSize(size);
    }

    private void SetTextSize(double size)
    {
        foreach (TextBox box in new[] { EnglishInput, Answer, Output }) box.FontSize = size;
        foreach (Button button in new[] { YesButton, NoButton }) button.FontSize = size;
    }

    // Undoes the most recent statement that changed the UKS.
    private void UndoClick(object sender, System.Windows.RoutedEventArgs e)
    {
        var module = (ModuleInterpret)ParentModule;
        Answer.Text = module.UndoLastInput();
        Output.Text = "";
        ShowYesNo(module.AsksYesOrNo);
    }
}
