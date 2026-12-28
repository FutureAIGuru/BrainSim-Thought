using System.Windows;
using System.Windows.Input;

namespace BrainSimulator.Modules;

public partial class ModuleInflectDlg : ModuleBaseDlg
{
    public ModuleInflectDlg()
    {
        InitializeComponent();
        // The parent module is set after construction.
        Loaded += (_, _) =>
        {
            ExampleRelationship.ItemsSource = Agent.ExampleRelationships();
            ExampleRelationship.SelectedItem = "hasPlural";
        };
    }

    private UKS.Agents.InflectionAgent Agent => ((ModuleInflect)ParentModule).Agent;
    private string Relationship => ExampleRelationship.SelectedItem as string ?? "";

    // Enter shows what the stored forms and the inflection rules make of the typed word.
    private void WordInputKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Output.Text = Agent.Report(WordInput.Text);
    }

    // Enter goes from the word to its form, and from the form adds the example.
    private void ExampleWordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        ExampleForm.Focus();
        ExampleForm.SelectAll();
    }

    private void ExampleFormKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        AddExample();
    }

    private void AddExampleClick(object sender, RoutedEventArgs e) => AddExample();

    private void AddExample()
    {
        Output.Text = Agent.AddExample(ExampleWord.Text, Relationship, ExampleForm.Text);
        ExampleWord.Focus();
        ExampleWord.SelectAll();
    }

    private void TryWordKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        Output.Text = Agent.UseExamples(TryWord.Text, Relationship);
    }

    private void TryWordClick(object sender, RoutedEventArgs e) => Output.Text = Agent.UseExamples(TryWord.Text, Relationship);

    private void RemoveRegularClick(object sender, RoutedEventArgs e) => Output.Text = Agent.RemoveRegularExamples(Relationship);

    private void ForgetExamplesClick(object sender, RoutedEventArgs e) => Output.Text = Agent.ForgetExamples(Relationship);
}
