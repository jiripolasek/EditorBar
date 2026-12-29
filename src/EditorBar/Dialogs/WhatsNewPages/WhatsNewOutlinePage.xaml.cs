// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using JPSoftworks.EditorBar.Controls;
using JPSoftworks.EditorBar.Services.StructureProviders;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline;
using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;
using JPSoftworks.EditorBar.ViewModels;

namespace JPSoftworks.EditorBar.Dialogs.WhatsNewPages;

public partial class WhatsNewOutlinePage : WhatsNewPageControl
{
    private const string Source = """
        enum OrderStatus { New, Shipped }

        interface Order {
          customer: string;
          date: string;
          status: OrderStatus;
        }

        class Orders {
          private items: Order[] = [];

          findByCustomer(id: string) {
            return this.items.filter(o => o.customer === id);
          }

          findByDate(date: string) {
            return this.items.filter(o => o.date === date);
          }

          findByStatus(s: OrderStatus) {
            return this.items.filter(o => o.status === s);
          }
        }
        """;

    /// <summary>Initializes a new instance of the <see cref="WhatsNewOutlinePage" /> class.</summary>
    public WhatsNewOutlinePage()
    {
        this.InitializeComponent();

        // Use line numbers as positions in this sample. No editor or parser is involved.
        var lines = Source.Replace("\r", string.Empty).Split('\n');
        OutlineNode Symbol(string name, OutlineKind kind)
        {
            int line = Array.FindIndex(lines, text => text.Contains(name + (kind == OutlineKind.Method ? "(" : " ")));
            return new OutlineNode(name, kind, new AnchorPointTextSpan(line, 1), line, kind == OutlineKind.Class ? lines.Length : line + 1);
        }

        var root = new OutlineNode(this.DocumentName.Text, OutlineKind.Section, default, 0, lines.Length);
        root.Add(Symbol("OrderStatus", OutlineKind.Enum));
        root.Add(Symbol("Order", OutlineKind.Interface));
        var orders = Symbol("Orders", OutlineKind.Class);
        root.Add(orders);
        orders.Add(Symbol("findByCustomer", OutlineKind.Method));
        var current = Symbol("findByDate", OutlineKind.Method);
        orders.Add(current);
        orders.Add(Symbol("findByStatus", OutlineKind.Method));

        var tree = new MemberTree();
        var hierarchy = new StructureHierarchy(root, root, OutlineFormat.TypeScript, current.NameSpan.Start, () => true, Navigate);
        tree.FilterTextBox.Tag = $"Filter {root.Name}";
        tree.SetOutline(new StructureTreeItems(hierarchy, view: null), string.Empty);
        tree.ShowCurrentButton.Click += (_, _) =>
        {
            tree.FilterTextBox.Clear();
            tree.ShowCurrentSymbol(current, focus: true);
        };
        this.OutlineHost.Content = tree;
        Navigate(current.NameSpan.Start);

        void Navigate(int line)
        {
            current = root.PathAt(line).Last();
            tree.TrackCaret(current);
            this.ParentCrumb.Visibility = current.Kind == OutlineKind.Method ? Visibility.Visible : Visibility.Collapsed;
            this.SymbolIcon.ImageMoniker = OutlineStructureProvider.GetIcon(current);
            this.SymbolName.Text = current.Name;

            const int visibleLines = 7;
            int first = Math.Max(0, Math.Min(line - 4, lines.Length - visibleLines));
            this.CodeLines.ItemsSource = Enumerable.Range(first, visibleLines)
                .Select(index => new { Number = index + 1, Code = lines[index], IsCurrent = index == line });
        }
    }

    private void ShowOutline(object sender, RoutedEventArgs e)
    {
        this.HiddenTab.Visibility = Visibility.Collapsed;
        this.ToolWindow.Visibility = Visibility.Visible;
        var tree = (MemberTree)this.OutlineHost.Content;
        tree.SetShowFilterBoxWhenEmpty(true);
        tree.FilterTextBox.Focus();
        tree.FilterTextBox.SelectAll();
    }

    private void HideOutline(object sender, RoutedEventArgs e)
    {
        this.ToolWindow.Visibility = Visibility.Collapsed;
        this.HiddenTab.Visibility = Visibility.Visible;
        this.HiddenTab.Focus();
    }

    private void CloseOutline(object sender, RoutedEventArgs e)
    {
        this.ToolWindow.Visibility = Visibility.Collapsed;
        this.OutlineButton.Focus();
    }

    private void ShowWindowOptions(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
    }
}
