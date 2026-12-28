using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BrainSimulator.Modules;

public partial class ModuleInterpretDlg : ModuleBaseDlg
{
    public ModuleInterpretDlg() => InitializeComponent();

    // Enter in the English input reads a new sentence, never an explanation of an earlier one; Enter in the
    // Added box adds to the last input (an explanation, relationships, a correction, yes/no). The reply goes to
    // Answer and each stage's results to Details.
    private void EnglishInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Remember(EnglishInput.Text);
        AddedInput.Text = "";
        var agent = ((ModuleInterpret)ParentModule).Agent;
        Show(agent.NewInput(EnglishInput.Text, rememberUnknownWords: true));
    }

    private void AddedInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Add(AddedInput.Text);
    }

    // The Added box is tinted while it expects input: an explanation, an answer to a question I couldn't
    // answer, or yes/no.
    private static readonly Brush expectingInput = new SolidColorBrush(Color.FromRgb(0xFF, 0xF3, 0xB0));

    private void ShowExpecting()
    {
        var agent = ((ModuleInterpret)ParentModule).Agent;
        bool expecting = agent.WaitsForAddedInput || agent.TakesAnAnswer;
        AddedInput.Background = expecting ? expectingInput : SystemColors.WindowBrush;
        AddedInput.ToolTip = expecting
            ? "Waiting for what you add: an explanation, the answer to the question (\"Fido is brown\", \"yes, because ...\"), or yes/no. Enter: add it. Empty: never mind."
            : "Enter: an explanation (sentences or [a->b->c] relationships) of the sentence waiting, a correction, or yes/no. Empty: never mind.";
    }

    private void Add(string input)
    {
        var agent = ((ModuleInterpret)ParentModule).Agent;
        Show(agent.Add(input, rememberUnknownWords: true));
        if (!agent.WaitsForAddedInput) AddedInput.Text = "";
    }

    private void Show(string report)
    {
        var agent = ((ModuleInterpret)ParentModule).Agent;
        Output.Text = report;
        Answer.Text = agent.Answer;
        ShowYesNo(agent.AsksYesOrNo);
        ShowExpecting();
    }

    // A yes/no question ("Did you mean ...?") is answered with one click, or by typing yes or no in the
    // Added box. The input box keeps the sentence the question is about.
    private void YesClick(object sender, RoutedEventArgs e) => Add("yes");
    private void NoClick(object sender, RoutedEventArgs e) => Add("no");

    private void ShowYesNo(bool show)
    {
        YesNoButtons.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) return;
        // Back to typing, not left on a button that has gone: in the Added box while a sentence waits to be explained.
        if (((ModuleInterpret)ParentModule).Agent.WaitsForAddedInput) AddedInput.Focus();
        else EnglishInput.Focus();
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
        foreach (TextBox box in new[] { EnglishInput, Answer, AddedInput, Output }) box.FontSize = size;
        foreach (Button button in new[] { YesButton, NoButton }) button.FontSize = size;
    }

    // Undoes the most recent statement that changed the UKS.
    private void UndoClick(object sender, System.Windows.RoutedEventArgs e)
    {
        var agent = ((ModuleInterpret)ParentModule).Agent;
        Answer.Text = agent.UndoLastInput();
        Output.Text = "";
        ShowYesNo(agent.AsksYesOrNo);
        ShowExpecting();
    }
}
