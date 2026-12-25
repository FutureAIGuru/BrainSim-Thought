/*
 * Brain Simulator Thought
 *
 * Copyright (c) 2026 Charles Simon
 *
 * This file is part of Brain Simulator Thought and is licensed under
 * the MIT License. You may use, copy, modify, merge, publish, distribute,
 * sublicense, and/or sell copies of this software under the terms of
 * the MIT License.
 *
 * See the LICENSE file in the project root for full license information.
 */

using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using UKS;
using UKS.Helpers;

namespace BrainSimulator.Modules;

public partial class ModuleUKSDlg : ModuleBaseDlg
{

    public static readonly DependencyProperty ThoughtObjectProperty = //used in TreeView items
    DependencyProperty.Register("Thought", typeof(Thought), typeof(TreeViewItem));
    public static readonly DependencyProperty TreeViewItemProperty = //used in Thought context menus
    DependencyProperty.Register("TreeViewItem", typeof(TreeViewItem), typeof(TreeViewItem));
    public static readonly DependencyProperty LinkObjectProperty = //used in Link context menus
    DependencyProperty.Register("LinkType", typeof(Thought), typeof(TreeViewItem));


    private const int maxDepth = 20;
    private readonly ObservableCollection<string> _rootHistory = new();
    private readonly List<string> _previousRoots = new();
    private string _currentRoot = "";
    private bool _goingBack;
    private int totalItemCount;
    private bool mouseInWindow; //prevent auto-update while the mouse is in the tree
    private bool busy;
    // A command (context menu, root change) changed what the tree shows: rebuild it once, even while paused.
    private bool updateRequested;
    private bool contextMenuOpen;
    private bool refreshQueued;
    private bool refreshAfterMenu;
    private List<string> expandedItems = new();
    private bool updateFailed;
    private DispatcherTimer dt;
    private string expandAll = "";  //all the children below this named node will be expanded
    private UKS.UKS theUKS = null;
    private readonly Dictionary<Thought, List<(ProgressBar Bar, TextBlock Value)>>
        _weightDisplays = new();

    public double DefaultThoughtWeightMaximum { get; set; } = 3;
    public double WeightBarWidth { get; set; } = 64;
    public double WeightBarHeight { get; set; } = 12;


    public ModuleUKSDlg()
    {
        InitializeComponent();
        theUKS = MainWindow.theUKS;
        Closed += (_, _) => dt?.Stop();
        RootBackButton.Click += (_, _) =>
        {
            if (_previousRoots.Count == 0) return;
            string root = _previousRoots[^1];
            _previousRoots.RemoveAt(_previousRoots.Count - 1);
            _goingBack = true;
            try { CommitRoot(root); }
            finally { _goingBack = false; }
        };
    }
    public override bool Draw(bool checkDrawTimer)
    {
        if (!base.Draw(checkDrawTimer)) return false;
        if (busy) return false;
        if (checkBoxAuto.IsChecked != true) return false;
        if (contextMenuOpen)
        {
            if (!checkDrawTimer) refreshAfterMenu = true;
            return false;
        }
        if (checkDrawTimer)
        {
            if (mouseInWindow || theTreeView.IsMouseOver || refreshQueued) return false;
            // Module-driven Draw calls can arrive above input priority. Defer and coalesce rebuilding
            // at ApplicationIdle, below ContextIdle, where WPF purges its weak-event tables. Every
            // rebuild leaves entries there for the discarded items; at Background a refresh was
            // always pending, the purge never ran, and the heap grew ~60 MB every 5 s.
            refreshQueued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                refreshQueued = false;
                if (!IsVisible || checkBoxAuto.IsChecked != true || contextMenuOpen ||
                    mouseInWindow || theTreeView.IsMouseOver)
                    return;
                Refresh();
            }));
            return true;
        }
        Refresh();
        return true;
    }

    private void LoadContentToTreeView()
    {
        //get the parameters
        ModuleUKS parent = (ModuleUKS)ParentModule;
        expandAll = parent.GetSavedDlgAttribute("ExpandAll");
        string root = parent.GetSavedDlgAttribute("Root");
        Thought Root = theUKS.Labeled(root);

        if (Root is null) Root = theUKS.Labeled("Thought");
        if (Root is null) return;
        string sizeString = parent.GetSavedDlgAttribute("fontSize");
        int.TryParse(sizeString, out int fontSize);
        if (fontSize != 0)
            theTreeView.FontSize = fontSize;
        //if the root is null, display the roots instead of the contetn
        if (!string.IsNullOrEmpty(root?.Trim()))
        {
            totalItemCount = 0;
            TreeViewItem tvi = new() { Header = CreateThoughtHeader(Root, Root.ToString()) };
            tvi.IsExpanded = true; //always expand the top-level item
            theTreeView.Items.Add(tvi);
            tvi.SetValue(ThoughtObjectProperty, Root);
            AddLinks(Root, tvi, 1, "");
            AddChildren(Root, tvi, 0, Root.Label);
        }
        else //search for unattached Thoughts
        {
            foreach (Thought t1 in theUKS.Roots())
            {
                TreeViewItem tvi = new() { Header = CreateThoughtHeader(t1, t1.Label) };
                tvi.SetValue(ThoughtObjectProperty, t1);
                theTreeView.Items.Add(tvi);
            }
        }
    }
    private void AddChildren(Thought t, TreeViewItem tvi, int depth, string parentLabel)
    {
        if (totalItemCount > 500) return;
        depth++;
        if (depth > maxDepth) return;

        List<Link> theChildren = t.LinksFrom.Where(x => x.LinkType.Label.StartsWith("is-a") && x.To is not null).ToList();
        theChildren = theChildren.OrderBy(x => x.From.Label, NaturalLabelComparer.Instance).ToList();
        if (detailsCB.IsChecked == true)
            theChildren = theChildren.OrderByDescending(x => x.From.Weight).ToList();

        foreach (Link l in theChildren)
        {
            //"l" is the link defining the is-a link so child is the from of it
            var child = l.From;
            TreeViewItem tviChild = GetTreeChildFormatted(parentLabel, child);
            tvi.Items.Add(tviChild);

            if (l.LinksTo.Count > 0)  //there is provenance on this is-a link
                AddLinks(l, tviChild, 1, parentLabel);

            if (tviChild.IsExpanded)
            {
                // load children and links
                AddLinks(child, tviChild, 1, parentLabel);
                AddChildren(child, tviChild, depth, parentLabel + "|" + child.Label);
            }
        }
    }
    private void AddLinks(Thought t, TreeViewItem tvi, int depth, string parentLabel)
    {
        if (t.LinksTo.Count == 0 && t is not Link lnk) return;

        //build the entry for the tabel of expanded items
        string currentLabel = "|" + parentLabel + "|" + (string.IsNullOrEmpty(t.Label) ? t.ToString() : t.Label);
        if (theUKS.IsSequenceElement(t)) //this skips over the level of the sequence element itself and only shows the links
            currentLabel = "|" + parentLabel;
        currentLabel = currentLabel.Replace("||", "|"); //needed to make top level work

        //add each of the links as a "child" of the parent entry
        //display is-a links if deteails are requested
        var sortedLinks = t.LinksTo.OrderBy(x => x?.LinkType?.Label).ToList();
        if (detailsCB.IsChecked == false)
            sortedLinks = t.LinksTo.Where(x => x.LinkType.Label != "is-a").OrderBy(x => x?.LinkType?.Label).ToList();
        foreach (Link l in sortedLinks)
        {
            //FOR DEMO ONLY...
            //if (l.LinkType.Label != "means") continue;
            if (showConditionals.IsChecked != true && l.LinkType.Label == "evidence") continue;
            if (showConditionals.IsChecked != true && !l.IsHeldPossible()) // what someone thinks is shown
                if (l.LinkType?.HasProperty("isPossible") == true || l.LinkType?.HasProperty("isConditional") == true ||
                    l.LinksTo.Any(link => link.LinkType?.HasProperty("isConditional") == true)) continue;
            TreeViewItem tviLink = GetTreeChildFormatted(currentLabel, l);
            tvi.Items.Add(tviLink);

            if (tviLink.IsExpanded && l.LinksTo.Count > 0) //get provenance, etc. on this link
                AddLinks(l, tviLink, depth, currentLabel);
            if (tviLink.IsExpanded && theUKS.IsSequenceElement(l?.To)) //expand sequence elements
                AddLinks(l.To, tviLink, depth, currentLabel + "|" + l.ToString());
        }
        if (reverseCB.IsChecked == true)
            AddLinksFrom(t, tvi, currentLabel);
    }
    private void AddLinksFrom(Thought t, TreeViewItem tvi, string parentLabel)
    {
        if (t.LinksFrom.Count == 0 && t is not Link lnk) return;

        //add the entry to the entry of expanded items
        parentLabel = "|" + parentLabel + "|" + (string.IsNullOrEmpty(t.Label) ? t.ToString() : t.Label);
        parentLabel = parentLabel.Replace("||", "|"); //needed to make top level work

        //add each of the links as a "child" of the parent entry
        //display is-a links if deteails are requested
        var sortedLinks = t.LinksFrom.OrderBy(x => x?.LinkType?.Label).ToList();
        foreach (Link r in sortedLinks)
        {
            if (showConditionals.IsChecked != true && !r.IsHeldPossible())
                if (r.LinkType?.HasProperty("isPossible") == true || r.LinkType?.HasProperty("isConditional") == true ||
                    r.LinksTo.Any(link => link.LinkType?.HasProperty("isConditional") == true)) continue;

            TreeViewItem tviLink = GetTreeChildFormatted(parentLabel, r);
            tvi.Items.Add(tviLink);
        }
    }


    //build and format the TreeView item for this Thought
    private TreeViewItem GetTreeChildFormatted(string parentLabel, Thought t)
    {
        Thought child = t;
        string header = "";
        if (t is SeqElement s1)
        { }
        else if (t is Link r)
        {
            //format a link-like line in the treeview
            header = FormatLinkForDisplay(r);
            //show sequence content unless details are selected
            if (r.From is SeqElement)
            {
                if (r.LinkType.Label == "VLU" || r.LinkType.Label == "timetonext")
                {
                    header = $"[{r.From.Label}→{r.LinkType.Label}→{r.To.Label}]";
                    if (r.To is Link)
                        header = $"[{r.From.Label}→{r.LinkType.Label}→{r.To.ToString()}]";
                }
            }
            if (r.To is SeqElement s)
            {
                var seqElements = theUKS.FlattenSequence(s);
                string joinCharacter = " ";
                if (r.LinkType.Label == "events" || seqElements.Count(x => x is Link l) > 0) joinCharacter = "\n\t\t"; //hack for better dieplay of longer items
                if (r.LinkType.Label == "NXT" || r.LinkType.Label == "FRST")
                {
                    header = $"[{r.From.Label}→{r.LinkType.Label}→{r.To.Label}]";
                }
                else
                {
                    if (seqElements.Count() > 0)
                    {
                        List<string> seqLabels = new();
                        foreach (var t1 in seqElements)
                            if (t1 is Link)
                                seqLabels.Add(t1.ToString());
                            else
                                seqLabels.Add(t1.Label);
                        int i = seqLabels[0].IndexOf(':');
                        string leftSide = seqLabels[0][..(i + 1)];

                        seqLabels = seqLabels
                            .Select(s =>
                            {
                                int i = s.IndexOf(':');
                                return i >= 0 ? s[(i + 1)..] : s;
                            }).ToList();
                        string sequence = "^" + leftSide + string.Join(joinCharacter, seqLabels);
                        header = $"[{r.From.Label}→{r.LinkType.Label}→{sequence}]";
                    }
                }
            }
        }
        else
        {
            //Format a node-like line in the treeview
            header = child.ToString();
            if (header == "")
                header = "\u25A1"; //put in a small empty box--if the header is unlabeled, so you can right-click 
        }

        header = AddDetails(t, header);

        //create the treeview entry
        TreeViewItem tviChild = new() { Header = CreateThoughtHeader(child, header) };

        if (detailsCB.IsChecked != true)
            SetLearnedStructureBackground(tviChild, child);

        //change color of thoughts which just fired or are about to expire
        tviChild.SetValue(ThoughtObjectProperty, child);
        if (child.FiredWithin(UKS.UKS.CyclesPerSecond / 2))
            tviChild.Background = new SolidColorBrush(Colors.LightGreen);
        if (child.TimeToLive != Thought.Forever && child.TimeToLive < 3 * UKS.UKS.CyclesPerSecond)
            tviChild.Background = new SolidColorBrush(Colors.LightYellow);

        //is this expanded?
        string currentLabel = "|" + parentLabel + "|" + (string.IsNullOrEmpty(child?.Label) ? child?.ToString() : child?.Label);
        currentLabel = currentLabel.Replace("||", "|"); //parentLabel may or may not have a leading '|'
        if (expandedItems.Contains(currentLabel))
            tviChild.IsExpanded = true;
        if (theUKS.Labeled(expandAll) is Thought expandRoot && child.AncestorsWithSelf().Contains(expandRoot) &&
            (child.Label == "" || !parentLabel.Contains("|" + child.Label)))
            tviChild.IsExpanded = true;
        // A collapsed item needs a placeholder child for WPF to show its expansion handle.
        if (!tviChild.IsExpanded &&
            (child.Children.Count > 0 ||
             child.LinksTo.Any(link =>
                 (detailsCB.IsChecked != false || link.LinkType?.Label != "is-a") &&
                 (showConditionals.IsChecked == true || link.IsHeldPossible() ||
                  (link.LinkType?.HasProperty("isPossible") != true &&
                   link.LinkType?.HasProperty("isConditional") != true &&
                   !link.LinksTo.Any(condition => condition.LinkType?.HasProperty("isConditional") == true)))) ||
             (reverseCB.IsChecked == true && child.LinksFrom.Count > 0) ||
             (child is Link relationship && theUKS.IsSequenceElement(relationship.To))))
            tviChild.Items.Add(new TreeViewItem());
        tviChild.Expanded += EmptyChild_Expanded;

        //WPF displays an expansion handle only when the item already has content.
        //Use an empty child as a placeholder until the real content is loaded.
        if (!tviChild.IsExpanded && tviChild.Items.Count == 0 && HasExpandableContent(child))
            tviChild.Items.Add(new TreeViewItem());

        totalItemCount++;
        return tviChild;
    }

    /// <summary>Shows secondary query parameters which Link.ToString does not include.</summary>
    internal static string FormatLinkForDisplay(Link link)
    {
        string fromText = link.From?.ToString() ?? string.Empty;
        string typeText = link.LinkType?.ToString() ?? string.Empty;
        string toText = link.To is Link nestedLink
            ? FormatLinkForDisplay(nestedLink)
            : link.To?.ToString() ?? string.Empty;
        string display = $"[{fromText}→{typeText}→{toText}]";
        Thought filterTarget = link.GetTargetOfFirstLinkOfType("filterBy");
        if (filterTarget is not null) display = $"[{display}→filterBy→{filterTarget.Label}]";
        string retVal = display;
        return retVal;
    }

    private object CreateThoughtHeader(Thought thought, string text)
    {
        ImageSource imageSource = GroundedImageResolver.LoadImage(thought);
        bool showWeight = weightBarsCB?.IsChecked == true &&
            (thought.IsPlastic || thought.Weight != 1f);
        if (imageSource is null && !showWeight) return text;

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        if (imageSource is not null)
        {
            panel.Children.Add(new Image
            {
                Source = imageSource,
                Width = 32,
                Height = 32,
                Stretch = Stretch.UniformToFill,
                Margin = new Thickness(0, 1, 6, 1),
            });
        }
        if (showWeight)
        {
            var thermometer = new ProgressBar
            {
                Minimum = 0,
                Width = Math.Max(20, WeightBarWidth),
                Height = Math.Max(6, WeightBarHeight),
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var weightValue = new TextBlock
            {
                Width = 38,
                Margin = new Thickness(0, 0, 7, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Right,
                FontSize = Math.Max(10, theTreeView.FontSize - 3),
            };
            UpdateWeightDisplay(thought, thermometer, weightValue);
            if (!_weightDisplays.TryGetValue(thought, out var displays))
            {
                displays = new List<(ProgressBar Bar, TextBlock Value)>();
                _weightDisplays.Add(thought, displays);
            }
            displays.Add((thermometer, weightValue));
            panel.Children.Add(thermometer);
            panel.Children.Add(weightValue);
        }
        panel.Children.Add(new TextBlock
        {
            Text = text,
            VerticalAlignment = VerticalAlignment.Center,
        });
        return panel;
    }

    private void UpdateWeightDisplays()
    {
        foreach (var entry in _weightDisplays)
            foreach (var display in entry.Value)
                UpdateWeightDisplay(entry.Key, display.Bar, display.Value);
    }

    private void UpdateWeightDisplay(
        Thought thought,
        ProgressBar thermometer,
        TextBlock weightValue)
    {
        double maximum = Math.Max(0.01, thought.MaxWeight);
        if (thought is not Link && maximum <= 1)
            maximum = Math.Max(maximum, DefaultThoughtWeightMaximum);
        double value = Math.Clamp(thought.Weight, 0, maximum);
        thermometer.Maximum = maximum;
        thermometer.Value = value;
        double fraction = value / maximum;
        if (fraction >= 0.7)
            thermometer.Foreground = thought.IsPlastic ? Brushes.LimeGreen : Brushes.SeaGreen;
        else if (fraction >= 0.3)
            thermometer.Foreground = Brushes.DodgerBlue;
        else
            thermometer.Foreground = Brushes.DarkOrange;
        string state = thought.IsPlastic ? "Plastic" : "Non-plastic";
        thermometer.ToolTip = $"{state}; weight {thought.Weight:0.00} / {maximum:0.00}";
        weightValue.Text = thought.Weight.ToString("0.00");
    }

    private static void SetLearnedStructureBackground(
        TreeViewItem treeItem,
        Thought thought)
    {
        Thought learnedParent = thought.Parents.FirstOrDefault(parent =>
            parent.Label == "LearnedClass" || parent.Label == "LearnedTemplate");
        if (learnedParent is null) return;

        if (!thought.IsPlastic)
        {
            //treeItem.Background = new SolidColorBrush(Colors.LightBlue);
            return;
        }

        List<Thought> plasticSiblings = learnedParent.Children
            .Where(sibling => sibling.IsPlastic)
            .OrderBy(sibling => sibling.Weight)
            .ThenBy(sibling => sibling.LastFiredCycle)
            .ToList();
        bool isLowestScoring = plasticSiblings.Count > 1 &&
            ReferenceEquals(plasticSiblings[0], thought);
        if (isLowestScoring)
            treeItem.Background = new SolidColorBrush(Colors.LightYellow);
        if (thought.Weight > 10)
            treeItem.Background = new SolidColorBrush(Colors.MediumAquamarine);
    }

    private bool HasExpandableContent(Thought t)
    {
        bool retVal = t.Children.Count > 0 || t.LinksTo.Count > 1; //The 1 assumse a single is-a relationship

        if (!retVal && reverseCB.IsChecked == true)
            retVal = t.LinksFrom.Count > 0;

        if (!retVal && t is Link link)
            retVal = theUKS.IsSequenceElement(link.To);

        return retVal;
    }

    // A Thought's time to live as mm:ss at the intended cycle rate; ∞ if it never expires.
    private static string TimeLeft(Thought t) => t.TimeToLive == Thought.Forever ? "∞" :
        TimeSpan.FromSeconds((double)t.TimeToLive / UKS.UKS.CyclesPerSecond).ToString(@"mm\:ss");

    //if the "details" box is checked, add the details
    private string AddDetails(Thought t, string header)
    {

        if (detailsCB.IsChecked == false) return header;
        string timeToLive = TimeLeft(t);
        if (t.Weight != 1f || t.TimeToLive != Thought.Forever)
            header = $"<{t.Weight.ToString("f2")}, {timeToLive}> " + header;
        if (t is Link r)
        {
            if (r.LinkType?.HasLink(default, default, "not") is not null) //prepend ! for negative  children
                header = "!" + header;
        }
        header += ": Children:" + t.Children.Count;
        header += " Links:" + t.LinksTo.Count;
        header += " Refs:" + t.LinksFrom.Count;
        return header;
    }


    //the treeview is populated only with expanded items or it would contain the entire UKS content
    //when an item is expanded, its content needs to be created into the treeview
    private void EmptyChild_Expanded(object sender, RoutedEventArgs e)
    {
        // what tree view item is this
        if (sender is TreeViewItem tvi)
        {
            Thought t = (Thought)tvi.GetValue(ThoughtObjectProperty);
            string parentLabel = "";
            TreeViewItem tvi1 = tvi;
            int depth = 0;
            //work your way up the tree to find all ancestors of this leaf
            while (tvi1.Parent is not null && tvi1.Parent is TreeViewItem tvi2)
            {
                tvi1 = tvi2;
                Thought t1 = (Thought)tvi1.GetValue(ThoughtObjectProperty);
                parentLabel = "|" + (string.IsNullOrEmpty(t1?.Label) ? t1?.ToString() : t1?.Label) + parentLabel;
                depth++;
            }
            string currentLabel = (parentLabel + "|" + (string.IsNullOrEmpty(t.Label) ? t.ToString() : t.Label))
                .Replace("||", "|");
            if (!expandedItems.Contains(currentLabel))
                expandedItems.Add(currentLabel);

            tvi.Items.Clear(); // delete empty child
            if (t.Children.Count > 0)
                AddChildren(t, tvi, depth, currentLabel);
            if (t.LinksTo.Count > 0)
                AddLinks(t, tvi, 1, parentLabel);
            else if (reverseCB.IsChecked == true && t.LinksFrom.Count > 0)
                AddLinksFrom(t, tvi, parentLabel);
            if (theUKS.IsSequenceElement((t as Link)?.To))
                AddLinks((t as Link)?.To, tvi, 1, currentLabel);
            e.Handled = true;
        }
    }

    //find out which tree items are already expanded by recursively following the tree items 
    private void FindExpandedItems(ItemCollection items, string parentLabel)
    {
        foreach (TreeViewItem tvi1 in items)
        {
            if (tvi1.GetValue(ThoughtObjectProperty) is not Thought t) continue;
            string currentLabel = (parentLabel + "|" + (string.IsNullOrEmpty(t.Label) ? t.ToString() : t.Label))
                .Replace("||", "|");
            if (tvi1.IsExpanded) expandedItems.Add(currentLabel);
            FindExpandedItems(tvi1.Items, currentLabel);
        }
    }

    //Context Menu creation and handling
    // The menu is built when an item is right-clicked, not for every tree line on every rebuild
    // (the tree is rebuilt several times a second, and each menu is a dozen WPF objects).
    private void TheTreeView_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        DependencyObject source = e.OriginalSource as DependencyObject;
        while (source is not null && source is not TreeViewItem)
            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        if (source is not TreeViewItem tvi || tvi.GetValue(ThoughtObjectProperty) is not Thought t) return;
        ContextMenu menu = t is Link link ? GetLinkContextMenu(link) : GetContextMenu(t, tvi);
        menu.PlacementTarget = tvi;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private ContextMenu GetContextMenu(Thought t, TreeViewItem tvi)
    {
        ContextMenu menu = new ContextMenu();
        menu.SetValue(ThoughtObjectProperty, t);
        menu.SetValue(TreeViewItemProperty, tvi);
        MenuItem mi = new();
        string thoughtLabel = "___";
        if (t is not null)
            thoughtLabel = t.Label;
        mi.Header = "Name: " + thoughtLabel;
        mi.IsEnabled = false;
        menu.Items.Add(mi);

        TextBox renameBox = new() { Text = thoughtLabel, Width = 200, Name = "RenameBox", Foreground = Brushes.White, Background = Brushes.DarkBlue };
        renameBox.PreviewKeyDown += RenameBox_PreviewKeyDown;

        mi = new();
        mi.Header = renameBox;
        menu.Items.Add(mi);

        mi = new();
        mi.Click += Mi_Click;
        if (t.Label == expandAll)
            mi.Header = "Collapse All";
        else
            mi.Header = "Expand All";
        menu.Items.Add(mi);
        mi = new();
        mi.Click += Mi_Click;
        mi.Header = "Delete";
        menu.Items.Add(mi);

        mi = new();
        mi.Click += Mi_Click;
        mi.Header = "Delete Child";
        menu.Items.Add(mi);

        mi = new();
        mi.Click += Mi_Click;
        mi.Header = "Make Root";
        menu.Items.Add(mi);
        mi = new();
        mi.Header = "Copy as Text";
        mi.Click += (_, _) => CopyTreeText(tvi);
        menu.Items.Add(mi);
        mi = new();
        mi.Click += Mi_Click;
        mi.Header = "Fire";
        menu.Items.Add(mi);
        //mi = new();
        //mi.Click += Mi_Click;
        //mi.Header = "Fetch GPT Info";
        //menu.Items.Add(mi);
        mi = new();
        mi.Header = "Parents:";
        if (t.Parents.Count == 0)
            mi.Header = "Parents: NONE";
        mi.IsEnabled = false;
        menu.Items.Add(mi);
        foreach (Thought t1 in t.Parents)
        {
            mi = new();
            mi.Click += Mi_Click;
            mi.Header = "    " + t1.Label;
            mi.SetValue(ThoughtObjectProperty, t1);
            menu.Items.Add(mi);
        }

        menu.Opened += Menu_Opened;
        menu.Closed += Menu_Closed;
        ApplyContextMenuTheme(menu);   // honor OS theme
        return menu;
    }

    private void Menu_Closed(object sender, RoutedEventArgs e)
    {
        contextMenuOpen = false;
        mouseInWindow = theTreeView.IsMouseOver;
        theTreeView.Background = mouseInWindow ? Brushes.LightSteelBlue : Brushes.LightGray;
        SetStatus(mouseInWindow ? "Paused" : "OK");
        if (refreshAfterMenu)
        {
            refreshAfterMenu = false;
            // A menu command may change the graph. Apply its deferred refresh
            // after the popup and its input handlers have finished closing.
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (IsVisible) Refresh();
            }));
        }
        else
            Draw(true);
    }

    private void Menu_Opened(object sender, RoutedEventArgs e)
    {
        contextMenuOpen = true;
        theTreeView.Background = Brushes.LightSteelBlue;
        SetStatus("Paused");
        //when the context menu opens, focus on the label and position text cursor to end
        if (sender is ContextMenu cm)
        {
            Control cc = Utils.FindByName(cm, "RenameBox");
            if (cc is TextBox tb)
            {
                tb.Focus();
                tb.Select(0, tb.Text.Length);
            }
        }
    }

    private void RenameBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is System.Windows.Controls.TextBox tb)
        {
            MenuItem mi = tb.Parent as MenuItem;
            ContextMenu cm = mi.Parent as ContextMenu;
            Thought t = (Thought)cm.GetValue(ThoughtObjectProperty);
            string testName = tb.Text + e.Key;
            Thought testThought = theUKS.Labeled(testName);
            if (testName != "" && testThought is not null && testThought != t)
            {
                tb.Background = new SolidColorBrush(Colors.Pink);
                return;
            }
            tb.Background = new SolidColorBrush(Colors.DarkBlue);
            if (e.Key == Key.Enter)
            {
                string oldLabel = t.Label;
                theUKS.ChangeUndoably($"rename {oldLabel} to {tb.Text}", () => t.Label = tb.Text);
                updateRequested = true;
                refreshAfterMenu = true;
                //clear any time-to-live on this new image
                if (t.LinksFrom.FindFirst(x => x.LinkType.Label == "is-a") is Link isALink)
                    isALink.TimeToLive = Thought.Forever;
                cm.IsOpen = false;
            }
            if (e.Key == Key.Escape)
            {
                cm.IsOpen = false;
            }
        }
    }

    private ContextMenu GetLinkContextMenu(Link r)
    {
        ContextMenu menu = new ContextMenu();
        menu.SetValue(LinkObjectProperty, r);
        MenuItem mi = new();
        mi.Header = $"Weight:  {r.Weight.ToString("0.00")}";
        mi.IsEnabled = false;
        menu.Items.Add(mi);

        mi = new();
        string timeToLive = TimeLeft(r);
        mi.Header = $"TTL: {timeToLive}";
        mi.IsEnabled = false;
        menu.Items.Add(mi);

        mi = new();
        mi.Click += Mi_Click;
        mi.Header = "Delete";
        menu.Items.Add(mi);

        //mi = new();
        //mi.Click += Mi_Click;
        //mi.Header = "Copy Text";
        //mi.SetValue(ThoughtObjectProperty, r);
        //menu.Items.Add(mi);

        mi = new();
        mi.Header = "Go To:";
        mi.IsEnabled = false;
        menu.Items.Add(mi);

        mi = new();
        mi.Click += Mi_Click;
        mi.Header = "    " + r.From.Label;
        mi.SetValue(ThoughtObjectProperty, r.From);
        menu.Items.Add(mi);

        mi = new();
        mi.Click += Mi_Click;
        mi.Header = "    " + r.LinkType.Label;
        mi.SetValue(ThoughtObjectProperty, r.LinkType);
        menu.Items.Add(mi);

        mi = new();
        mi.Click += Mi_Click;
        mi.Header = "    " + r.To?.Label;
        mi.SetValue(ThoughtObjectProperty, r.To);
        menu.Items.Add(mi);

        menu.Opened += Menu_Opened;
        menu.Closed += Menu_Closed;
        ApplyContextMenuTheme(menu);   // honor OS theme
        return menu;
    }

    private void Mi_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem mi)
        {
            ContextMenu m = mi.Parent as ContextMenu;
            //handle setting parent to root
            Thought tParent = (Thought)mi.GetValue(ThoughtObjectProperty);
            if (tParent is not null)
            {
                CommitRoot(tParent.Label);
                return;
            }
            Thought t = (Thought)m.GetValue(ThoughtObjectProperty);
            if (t is null)  //we don't know what this case does.  But it deletes the link.
            {
                Link r = m.GetValue(LinkObjectProperty) as Link;
                theUKS.ChangeUndoably($"delete {r}", () => (r.From as Thought).RemoveLink(r));
                RequestUpdate();
                return;
            }
            ModuleUKS parent = (ModuleUKS)ParentModule;
            switch (mi.Header)
            {
                case "Copy Text":
                    //copy the text of the link to the clipboard
                    break;
                case "Expand All":
                    expandAll = t.Label;
                    expandedItems.Clear();
                    expandedItems.Add("|Thought|Object");
                    parent.SetSavedDlgAttribute("ExpandAll", expandAll);
                    updateFailed = true; //this forces the expanded items list not to rebuild
                    break;
                case "Collapse All":
                    expandAll = "";
                    expandedItems.Clear();
                    expandedItems.Add("|Thought|Object");
                    updateFailed = true;
                    parent.SetSavedDlgAttribute("ExpandAll", expandAll);
                    break;
                case "Fetch GPT Info":
                    //the following is an async call so an immediate refresh is not useful
                    //ModuleGPTInfo.GetChatGPTData(t.Label);
                    break;
                case "Fire":
                    t.Fire();
                    var ActionModule = MainWindow.theWindow?.activeModules.OfType<ModuleAction>().FirstOrDefault();
                    if (ActionModule is not null)
                        ActionModule.TakeActrion(t);
                    break;
                case "Delete":
                    //theUKS.DeleteDescendants(t);
                    theUKS.ChangeUndoably($"delete {t.Label}", t.Delete);
                    break;
                case "Delete Child":
                    //figure out which item (and its parent) clicked us
                    TreeViewItem tvi = (TreeViewItem)m.GetValue(TreeViewItemProperty);
                    DependencyObject parent1 = VisualTreeHelper.GetParent((DependencyObject)tvi);
                    while (parent1 is not null && !(parent1 is TreeViewItem))
                        parent1 = VisualTreeHelper.GetParent(parent1);
                    Thought parentThought = (Thought)parent1?.GetValue(ThoughtObjectProperty);
                    //now delete the link
                    if (parentThought is not null && t is not null)
                        theUKS.ChangeUndoably($"delete child {t.Label} of {parentThought.Label}", () => t.RemoveParent(parentThought));
                    break;
                case "Make Root":
                    CommitRoot(t.Label);
                    break;
            }
            RequestUpdate();
        }
    }

    // Shows a command's result once while the tree is paused. The rebuild happens now if it can;
    // if the menu is still closing, the next timer tick does it.
    private void RequestUpdate()
    {
        updateRequested = true;
        Refresh();
    }

    //EVENTS
    private void TheTreeView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Draw(true);
    }

    private void UpdateStatusLabel()
    {
        uksStatusLabel.Content = theUKS.ThoughtCount() + " Thoughts  " + theUKS.LinkCount() + " Links.";
        Title = "The Universal Knowledgs Store (UKS)  --  File: " + Path.GetFileNameWithoutExtension(theUKS.FileName);
    }

    private bool _isTextChangingInternally = true;  //lockout so we can change the text without retriggering the event
    private void TextBoxRoot_KeyDown(object sender, KeyEventArgs e)
    {
        var tb = comboRoot.Template.FindName("PART_EditableTextBox", comboRoot) as TextBox;
        if (tb is null) return;
        // Allow text changes when keys like backspace, delete are pressed
        if (e.Key == Key.Back || e.Key == Key.Delete)
        {
            _isTextChangingInternally = true;
            int caretIndex = tb.CaretIndex;
            if (e.Key == Key.Back) caretIndex--;
            if (caretIndex < 0) caretIndex = 0;
            comboRoot.Text = comboRoot.Text.Substring(0, caretIndex);
            tb.CaretIndex = caretIndex;
            e.Handled = true;
            _isTextChangingInternally = false;
            if (e.Key == Key.Back)
                textBoxRoot_TextChanged(null, null);
        }
        if (e.Key == Key.Enter)
        {
            CommitRoot(comboRoot.Text);
            tb.SelectionLength = 0;
        }
    }
    private void textBoxRoot_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isTextChangingInternally)
            return;

        string searchText = comboRoot.Text;
        if (comboRoot.SelectedItem is string selectedRoot &&
            !selectedRoot.Equals(searchText, StringComparison.OrdinalIgnoreCase))
        {
            // Editing the text does not automatically clear the ComboBox
            // selection. Without this, the old history item remains selected
            // and choosing it from the dropdown produces no selection change.
            _isTextChangingInternally = true;
            comboRoot.SelectedIndex = -1;
            comboRoot.Text = searchText;
            _isTextChangingInternally = false;
        }
        if (!string.IsNullOrEmpty(searchText))
        {
            string suggestion = theUKS.LabeledStartingWith(searchText).FirstOrDefault()?.Label;

            if (suggestion is not null && !suggestion.Equals(searchText, StringComparison.OrdinalIgnoreCase))
            {
                var tb = comboRoot.Template.FindName("PART_EditableTextBox", comboRoot) as TextBox;
                if (tb is null) return;
                int caretIndex = tb.CaretIndex;
                _isTextChangingInternally = true;
                comboRoot.Text = suggestion;
                tb.CaretIndex = caretIndex;
                tb.SelectionStart = caretIndex;
                tb.SelectionLength = suggestion.Length - caretIndex;
                tb.SelectionOpacity = .4;
                _isTextChangingInternally = false;
            }
        }
        // While typing, the text stays as typed: labels match regardless of case, so writing the
        // matched label back ("No" finds NO) would replace the text and move the caret to the start.
        CommitRoot(comboRoot.Text, keepTypedText: true);
    }

    private void ComboRoot_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isTextChangingInternally) return;
        string selectedRoot = comboRoot.SelectedItem as string;
        if (string.IsNullOrWhiteSpace(selectedRoot)) return;

        _isTextChangingInternally = true;
        comboRoot.Text = selectedRoot;
        _isTextChangingInternally = false;
        CommitRoot(selectedRoot);
    }

    private void CommitRoot(string root, bool keepTypedText = false)
    {
        ModuleUKS parent = ParentModule as ModuleUKS;
        if (parent is null) return;

        // Keep visited roots in the menu, with a separate trail for repeated Back clicks.
        Thought selectedRoot = theUKS?.Labeled(root);
        if (selectedRoot is not null)
        {
            root = selectedRoot.Label;
            if (!string.Equals(_currentRoot, root, StringComparison.OrdinalIgnoreCase))
            {
                if (!_goingBack && !string.IsNullOrEmpty(_currentRoot))
                    _previousRoots.Add(_currentRoot);
                _currentRoot = root;
            }
            AddRootToHistory(root);
        }
        if (!keepTypedText)
        {
            _isTextChangingInternally = true;
            comboRoot.Text = root;
            _isTextChangingInternally = false;
        }
        RootBackButton.IsEnabled = _previousRoots.Count > 0;
        parent.SetSavedDlgAttribute("Root", root);
        RequestUpdate();
    }

    //using the mouse-wheel while pressing ctrl key changes the font size
    // Ctrl+A marks the whole tree for copying (the status line says so); Ctrl+C then copies every
    // visible line, else the selected item and what is open under it. A click ends Ctrl+A. The keys
    // are taken at the window, so they work with the mouse over the tree without clicking an entry
    // first; with the keyboard in a text box (the root) they stay that box's, unless the mouse is
    // over the tree.
    private bool allSelected;

    private void Dlg_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0 || contextMenuOpen) return;
        if (!mouseInWindow && !theTreeView.IsKeyboardFocusWithin) return;
        if (e.Key == Key.A)
        {
            SelectAll(true);
            e.Handled = true;
        }
        else if (e.Key == Key.C)
        {
            if (allSelected || theTreeView.SelectedItem is not TreeViewItem selected) CopyTreeText(null);
            else CopyTreeText(selected);
            e.Handled = true;
        }
    }

    private void TheTreeView_PreviewMouseDown(object sender, MouseButtonEventArgs e) => SelectAll(false);

    private void SelectAll(bool select)
    {
        if (select == allSelected) return;
        allSelected = select;
        SetStatus(select ? "All selected: Ctrl+C copies the tree as text" : mouseInWindow ? "Paused" : "OK");
    }

    /// <summary>
    /// Puts the tree's text on the clipboard as shown, one line per item, indented two spaces per
    /// level: the item given and what is expanded under it, or the whole tree for null. Collapsed
    /// items' contents (not built yet) are left out.
    /// </summary>
    private void CopyTreeText(TreeViewItem from)
    {
        var text = new System.Text.StringBuilder();
        if (from is not null) Append(from, 0);
        else foreach (object item in theTreeView.Items) if (item is TreeViewItem tvi) Append(tvi, 0);
        if (text.Length == 0) return;
        try { Clipboard.SetText(text.ToString()); }
        catch (System.Runtime.InteropServices.COMException) { return; } // The clipboard is busy: try again.
        SelectAll(false);
        SetStatus($"Copied {text.ToString().Split('\n').Length - 1} lines");

        void Append(TreeViewItem item, int depth)
        {
            string header = HeaderText(item.Header);
            if (header == "") return; // A placeholder for an unexpanded item's contents.
            text.Append(new string(' ', 2 * depth)).AppendLine(header);
            if (!item.IsExpanded) return;
            foreach (object child in item.Items)
                if (child is TreeViewItem tvi) Append(tvi, depth + 1);
        }
    }

    private static string HeaderText(object header) => header switch
    {
        null => "",
        string text => text,
        TextBlock block => block.Text,
        Panel panel => string.Join(" ", panel.Children.OfType<TextBlock>().Select(block => block.Text).Where(text => text != "")),
        _ => header.ToString() ?? "",
    };

    private void theTreeView_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if ((Keyboard.GetKeyStates(Key.LeftCtrl) & KeyStates.Down | Keyboard.GetKeyStates(Key.RightCtrl) & KeyStates.Down) != 0)
        {
            if (e.Delta < 0)
            {
                if (theTreeView.FontSize > 2)
                    theTreeView.FontSize -= 1;
            }
            else if (e.Delta > 0)
            {
                theTreeView.FontSize += 1;
            }
            ModuleUKS parent = (ModuleUKS)ParentModule;
            parent.SetSavedDlgAttribute("fontSize", theTreeView.FontSize.ToString());

        }
    }

    private void CheckBoxAuto_Checked(object sender, RoutedEventArgs e)
    {
        if (dt is null)
        {
            // ApplicationIdle, not the default Background: see Draw (WPF's idle-time cleanup must get a turn).
            dt = new DispatcherTimer(DispatcherPriority.ApplicationIdle)
            {
                Interval = new TimeSpan(0, 0, 0, 0, 200)
            };
            dt.Tick += Dt_Tick;
        }
        dt.Start();
    }

    private void Dt_Tick(object sender, EventArgs e)
    {
        if (checkBoxAuto.IsChecked != true || !IsVisible) return;
        if (contextMenuOpen) return;
        if (updateRequested)
            Refresh();
        else if (!mouseInWindow)
            Draw(true);
        else if (weightBarsCB?.IsChecked == true)
            UpdateWeightDisplays();
        if (RefreshButton is not null)
            RefreshButton.Visibility = Visibility.Hidden;
    }

    private void CheckBoxAuto_Unchecked(object sender, RoutedEventArgs e)
    {
        dt?.Stop();
        if (RefreshButton is not null) RefreshButton.Visibility = Visibility.Visible;
    }

    private void CheckBox_Checked(object sender, RoutedEventArgs e)
    {
        SaveWeightBarsPreference(sender);
        Draw(false);
    }

    private void CheckBox_Unchecked(object sender, RoutedEventArgs e)
    {
        SaveWeightBarsPreference(sender);
        Draw(false);
    }

    private void SaveWeightBarsPreference(object sender)
    {
        if (!ReferenceEquals(sender, weightBarsCB) ||
            ParentModule is not ModuleUKS parent)
            return;

        parent.SetSavedDlgAttribute(
            "WeightBars",
            weightBarsCB.IsChecked == true ? "True" : "");
    }

    private void TheTreeView_MouseEnter(object sender, MouseEventArgs e)
    {
        mouseInWindow = true;
        theTreeView.Background = new SolidColorBrush(Colors.LightSteelBlue);
        SetStatus("Paused");

    }
    private void TheTreeView_MouseLeave(object sender, MouseEventArgs e)
    {
        mouseInWindow = false;
        if (contextMenuOpen) return;
        theTreeView.Background = new SolidColorBrush(Colors.LightGray);
        SetStatus("OK");
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        Refresh();
    }

    private void Refresh()
    {
        if (busy) return;
        if (contextMenuOpen)
        {
            refreshAfterMenu = true;
            return;
        }
        busy = true;
        try
        {
            if (!updateFailed)
            {
                expandedItems.Clear();
                FindExpandedItems(theTreeView.Items, "");
            }
            updateFailed = false;

            UpdateStatusLabel();

            _weightDisplays.Clear();
            theTreeView.Items.Clear();
            LoadContentToTreeView();
            updateRequested = false;
        }
        catch (Exception e)
        {
            // Show why a rebuild failed instead of leaving a half-built tree silently.
            updateFailed = true;
            SetStatus($"Refresh failed: {e.GetType().Name}: {e.Message}");
            System.Diagnostics.Debug.WriteLine($"ModuleUKSDlg.Refresh failed (expandAll={expandAll}): {e}");
        }
        finally
        {
            busy = false;
        }
    }

    private void InitializeButton_Click(object sender, RoutedEventArgs e)
    {
        ModuleUKS parent = (ModuleUKS)base.ParentModule;

        theUKS.CreateInitialStructure();
        parent.Initialize();

        CollapseAll();
        expandAll = parent.GetSavedDlgAttribute("ExpandAll");
        if (expandAll is null) expandAll = "";
        string root = parent.GetSavedDlgAttribute("Root");
        if (string.IsNullOrEmpty(root))
            root = "Thought";
        comboRoot.Text = root;
        Refresh();
    }

    private void CollapseAll()
    {
        foreach (TreeViewItem item in theTreeView.Items)
            CollapseTreeviewItems(item);
    }

    //recursively collapse all the children
    private void CollapseTreeviewItems(TreeViewItem Item)
    {
        Item.IsExpanded = false;

        foreach (TreeViewItem item in Item.Items)
        {
            item.IsExpanded = false;

            if (item.HasItems)
                CollapseTreeviewItems(item);
        }
    }
    private void Dlg_Loaded(object sender, RoutedEventArgs e)
    {
        ModuleUKS parent = (ModuleUKS)ParentModule;
        LoadRootHistory(parent.GetSavedDlgAttribute("RootHistory"));
        string root = parent.GetSavedDlgAttribute("Root");
        CommitRoot(string.IsNullOrEmpty(root) ? "Thought" : root);
        weightBarsCB.IsChecked =
            parent.GetSavedDlgAttribute("WeightBars") == "True";
    }

    private string Browse(bool open)
    {
        string path = "";
        System.Windows.Forms.FileDialog dlg;
        if (open)
            dlg = new System.Windows.Forms.OpenFileDialog
            {
                Title = "Select UKS .txt file",
                Filter = "UKS text (*.txt)|*.txt|All files (*.*)|*.*",
                CheckFileExists = false,
                Multiselect = false
            };
        else
            dlg = new System.Windows.Forms.SaveFileDialog
            {
                Title = "Select UKS .txt file",
                Filter = "UKS text (*.txt)|*.txt|All files (*.*)|*.*",
                CheckFileExists = false,
            };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            path = dlg.FileName;
        return path;
    }

    // Undoes the most recent change to the UKS, made here or in another dialog.
    private void UndoButton_Click(object sender, RoutedEventArgs e)
    {
        SetStatus(theUKS.UndoLast() is string undone ? $"Undone: {undone}" : "Nothing to undo.");
        Refresh();
    }

    private async void ImportButton_Click(object sender, RoutedEventArgs e)
    {
        SetStatus("");
        var path = Browse(true); ;
        if (string.IsNullOrEmpty(path)) return;

        if (string.IsNullOrWhiteSpace(path))
        {
            SetStatus("Choose a file first.");
            return;
        }
        if (!File.Exists(path))
        {
            SetStatus("File not found.");
            return;
        }

        try
        {
            ModuleUKS parent = (ModuleUKS)base.ParentModule;
            // Run ingest off the UI thread to keep the window responsive
            await Task.Run(() => theUKS.ImportTextFile(path));

            SetStatus("Success");
        }
        catch (Exception ex)
        {
            Mouse.OverrideCursor = null;

            // Show a friendly error, but include details for debugging.
            System.Windows.MessageBox.Show(this,
                "Import failed.\n\n" + ex.Message,
                "UKS Import",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    private async void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        var path = Browse(true); ;
        if (string.IsNullOrEmpty(path)) return;

        if (string.IsNullOrWhiteSpace(path))
        {
            SetStatus("Choose a file first.");
            return;
        }
        try
        {
            ModuleUKS parent = (ModuleUKS)base.ParentModule;
            //get the root to save the contents of from the UKS dialog root
            string root = parent.GetSavedDlgAttribute("Root");
            await Task.Run(() => theUKS.ExportTextFile(root, path));
            SetStatus("Success");
        }
        catch (Exception ex)
        {
            Mouse.OverrideCursor = null;

            // Show a friendly error, but include details for debugging.
            System.Windows.MessageBox.Show(this,
                "Import failed.\n\n" + ex.Message,
                "UKS Import",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Mouse.OverrideCursor = null;
        }
    }

    private void LoadRootHistory(string raw)
    {
        bool wasChanging = _isTextChangingInternally;
        _isTextChangingInternally = true;
        try
        {
            _rootHistory.Clear();
            if (!string.IsNullOrEmpty(raw))
                foreach (string root in raw.Split('|').Where(x => !string.IsNullOrWhiteSpace(x)))
                    if (!_rootHistory.Contains(root)) _rootHistory.Add(root);
            UpdateRootHistoryItems();
        }
        finally { _isTextChangingInternally = wasChanging; }
    }

    private void AddRootToHistory(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        int existing = -1;
        for (int i = 0; i < _rootHistory.Count; i++)
            if (string.Equals(_rootHistory[i], value, StringComparison.OrdinalIgnoreCase))
            {
                existing = i;
                break;
            }
        if (existing == 0) return;
        bool wasChanging = _isTextChangingInternally;
        _isTextChangingInternally = true;
        try
        {
            // Move the existing item without removing it from the ComboBox selection.
            if (existing >= 0) _rootHistory.Move(existing, 0);
            else _rootHistory.Insert(0, value);
        }
        finally { _isTextChangingInternally = wasChanging; }
        if (ParentModule is ModuleUKS parent)
            parent.SetSavedDlgAttribute("RootHistory", string.Join("|", _rootHistory));
    }

    private void UpdateRootHistoryItems()
    {
        // Bind once. Replacing ItemsSource during SelectionChanged clears the selected
        // item while WPF is still updating the editable text, which can blank the root.
        if (ReferenceEquals(comboRoot.ItemsSource, _rootHistory)) return;
        string currentText = comboRoot.Text;
        var editor = comboRoot.Template?.FindName("PART_EditableTextBox", comboRoot) as TextBox;
        int selectionStart = editor?.SelectionStart ?? 0;
        int selectionLength = editor?.SelectionLength ?? 0;
        bool wasChanging = _isTextChangingInternally;
        _isTextChangingInternally = true;
        comboRoot.ItemsSource = _rootHistory;
        comboRoot.Text = currentText;
        // Updating the menu must preserve the selected autocomplete suffix while typing.
        editor?.Select(selectionStart, selectionLength);
        _isTextChangingInternally = wasChanging;
    }

    private readonly bool darkMode = IsDarkMode();   // read once: the registry read was per menu
    private static bool IsDarkMode()
    {
        const string personalize = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        object value = Registry.GetValue(personalize, "AppsUseLightTheme", 1);
        return value is int i && i == 0;
    }

    private void ApplyContextMenuTheme(ContextMenu menu)
    {
        if (menu is null || !darkMode) return;

        var bg = new SolidColorBrush(Color.FromRgb(45, 45, 48));
        var fg = Brushes.White;
        var disabled = Brushes.LightGray;

        menu.Background = bg;
        menu.Foreground = fg;

        foreach (var item in menu.Items.OfType<FrameworkElement>())
        {
            if (item is MenuItem mi)
            {
                if (mi.IsEnabled == false)
                {
                    mi.IsEnabled = true;
                    mi.Focusable = false;
                    mi.StaysOpenOnClick = true;
                    mi.IsHitTestVisible = false;
                    mi.Foreground = disabled;
                }
                else
                {
                    mi.Foreground = fg;
                }
                mi.Background = bg;
                mi.BorderThickness = new Thickness(0);
                if (mi.Header is TextBox tbHeader)
                {
                    tbHeader.Background = bg;
                    tbHeader.Foreground = fg;
                    tbHeader.BorderBrush = bg;
                    tbHeader.CaretBrush = fg;
                    tbHeader.SelectionBrush = fg;
                }
            }
        }
    }
    /// <summary>
    /// Compares labels so that trailing numeric suffixes are sorted numerically
    /// (e.g. class1, class2, class10, class11) instead of purely lexicographically
    /// (which would produce class1, class10, class11, class2).
    /// </summary>
    private class NaturalLabelComparer : IComparer<string>
    {
        public static readonly NaturalLabelComparer Instance = new();

        private static readonly Regex TrailingNumberRegex = new(@"^(.*?)(\d+)$", RegexOptions.Compiled);

        public int Compare(string x, string y)
        {
            if (x == null && y == null) return 0;
            if (x == null) return -1;
            if (y == null) return 1;

            var mx = TrailingNumberRegex.Match(x);
            var my = TrailingNumberRegex.Match(y);

            if (mx.Success && my.Success)
            {
                string prefixX = mx.Groups[1].Value;
                string prefixY = my.Groups[1].Value;
                int prefixCompare = string.Compare(prefixX, prefixY, StringComparison.OrdinalIgnoreCase);
                if (prefixCompare != 0) return prefixCompare;

                // Prefixes match (or both empty) - compare numerically.
                // Use BigInteger-safe comparison by comparing length first, then value,
                // to correctly handle arbitrarily long numeric suffixes.
                string numX = mx.Groups[2].Value;
                string numY = my.Groups[2].Value;
                if (numX.Length != numY.Length)
                    return numX.Length.CompareTo(numY.Length);
                return string.Compare(numX, numY, StringComparison.Ordinal);
            }

            // Fall back to standard string comparison when there's no trailing numeric suffix.
            return string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
        }
    }
}
