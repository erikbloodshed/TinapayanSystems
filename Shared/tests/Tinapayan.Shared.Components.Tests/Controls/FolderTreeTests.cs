using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Reflection;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components.Web;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Trees;
using Tinapayan.Shared.Testing.Components;

namespace Tinapayan.Shared.Components.Tests.Controls;

/// <summary>
/// FolderTree: the Raw Materials, Sub-Recipes and Products lists. The screen's state owns the folders, which are
/// open and the rows picked; the tree draws them and changes them as rows are clicked and keys pressed.
/// </summary>
public class FolderTreeTests
{
    private sealed class Node(string name, params Node[] children)
    {
        public string Name { get; } = name;

        /// <summary>Null for a record, which holds nothing.</summary>
        public List<Node>? Children { get; } = children.Length > 0 || name.EndsWith('/') ? [.. children] : null;

        public bool IsExpanded { get; set; }
    }

    private readonly Node _breads = new("Breads/", new Node("Asado Roll"), new Node("Pandesal"));
    private readonly Node _cakes = new("Cakes/");
    private readonly List<object> _selected = [];

    private IRenderedComponent<FolderTree<Node>> Render(BunitContext context) =>
        context.Render<FolderTree<Node>>(parameters => parameters
            .Add(tree => tree.Roots, [_breads, _cakes])
            .Add(tree => tree.ChildrenOf, node => node.Children)
            .Add(tree => tree.IsExpanded, node => node.IsExpanded)
            .Add(tree => tree.SetExpanded, (node, open) => node.IsExpanded = open)
            .Add(tree => tree.Selected, _selected)
            .Add(tree => tree.KeyOf, node => node.Name)
            .Add(tree => tree.RowTemplate, node => $"<span class=\"title\">{node.Name}</span>"));

    private static IEnumerable<string> Titles(IRenderedComponent<FolderTree<Node>> tree) =>
        tree.FindAll(".tree-row .title").Select(title => title.TextContent);

    /// <summary>Each row's click handler, by the id the page knows it by: a different id is a handler swapped in.</summary>
    private static List<string?> ClickHandlers(IRenderedComponent<FolderTree<Node>> tree) =>
        [.. tree.FindAll(".tree-row").Select(row => row.GetAttribute("blazor:onclick"))];

    [Test]
    public async Task A_rows_handlers_are_kept_when_the_tree_is_drawn_again()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var tree = Render(context);
        var before = ClickHandlers(tree);

        // Drawn again, as its screen draws it for any change it shows, with the rows as they were.
        tree.Render();

        before.Should().HaveCount(4).And.NotContainNulls().And.OnlyHaveUniqueItems();
        ClickHandlers(tree).Should().Equal(before);
    }

    [Test]
    public async Task A_row_added_gets_its_own_handlers_and_the_others_keep_theirs()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var tree = Render(context);
        var before = ClickHandlers(tree);

        _breads.Children!.Add(new Node("Spanish Bread"));
        tree.Render();

        var after = ClickHandlers(tree);
        Titles(tree).Should().Equal("Breads/", "Asado Roll", "Pandesal", "Spanish Bread", "Cakes/");
        after.Should().HaveCount(5).And.OnlyHaveUniqueItems();
        after.Take(3).Should().Equal(before.Take(3));
        after[4].Should().Be(before[3]);
    }

    [Test]
    public async Task A_closed_folders_rows_arent_drawn()
    {
        await using var context = AppServices.NewContext();

        var tree = Render(context);

        Titles(tree).Should().Equal("Breads/", "Cakes/");
        tree.Find(".tree-row").GetAttribute("aria-expanded").Should().Be("false");
    }

    [Test]
    public async Task Clicking_a_folder_picks_it_and_opens_or_closes_it()
    {
        await using var context = AppServices.NewContext();
        var tree = Render(context);

        await tree.Find(".tree-row").ClickAsync(new MouseEventArgs());

        _breads.IsExpanded.Should().BeTrue();
        _selected.Should().Equal(_breads);
        Titles(tree).Should().Equal("Breads/", "Asado Roll", "Pandesal", "Cakes/");

        await tree.Find(".tree-row").ClickAsync(new MouseEventArgs());

        _breads.IsExpanded.Should().BeFalse();
        Titles(tree).Should().Equal("Breads/", "Cakes/");
    }

    [Test]
    public async Task Clicking_a_record_picks_it_alone_and_Ctrl_adds_another()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var tree = Render(context);

        await tree.FindAll(".tree-row")[1].ClickAsync(new MouseEventArgs());
        _selected.Should().Equal(_breads.Children![0]);
        tree.FindAll(".tree-row.selected .title").Select(title => title.TextContent).Should().Equal("Asado Roll");

        await tree.FindAll(".tree-row")[2].ClickAsync(new MouseEventArgs { CtrlKey = true });
        _selected.Should().Equal(_breads.Children[0], _breads.Children[1]);

        await tree.FindAll(".tree-row")[2].ClickAsync(new MouseEventArgs());
        _selected.Should().Equal(_breads.Children[1]);
    }

    [Test]
    public async Task Shift_click_picks_every_row_from_the_first_picked_to_the_one_clicked()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var tree = Render(context);

        await tree.FindAll(".tree-row")[1].ClickAsync(new MouseEventArgs());
        await tree.FindAll(".tree-row")[3].ClickAsync(new MouseEventArgs { ShiftKey = true });

        _selected.Should().Equal(_breads.Children![0], _breads.Children[1], _cakes);
    }

    [Test]
    public async Task The_arrows_move_through_the_rows_drawn_and_open_and_close_folders()
    {
        await using var context = AppServices.NewContext();
        var tree = Render(context);
        var list = tree.Find(".folder-tree");

        await list.KeyDownAsync(Key.Down);
        _selected.Should().Equal(_breads);

        await list.KeyDownAsync(Key.Right);
        _breads.IsExpanded.Should().BeTrue();

        await list.KeyDownAsync(Key.Down);
        _selected.Should().Equal(_breads.Children![0]);

        // Left on a record goes up to its folder; Left again closes the folder.
        await list.KeyDownAsync(Key.Left);
        _selected.Should().Equal(_breads);
        await list.KeyDownAsync(Key.Left);
        _breads.IsExpanded.Should().BeFalse();

        await list.KeyDownAsync(Key.End);
        _selected.Should().Equal(_cakes);
        await list.KeyDownAsync(Key.Home);
        _selected.Should().Equal(_breads);
    }

    [Test]
    public async Task A_right_click_on_a_row_or_the_list_doesnt_open_the_browsers_menu()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;

        var tree = Render(context);

        // A row keeps its right-click from the list, so the list's preventDefault doesn't cover it: each needs its own.
        tree.Find(".folder-tree").HasAttribute("blazor:oncontextmenu:preventdefault").Should().BeTrue();
        tree.FindAll(".tree-row").Should().HaveCount(4)
            .And.OnlyContain(row => row.HasAttribute("blazor:oncontextmenu:preventdefault"));
    }

    /// <summary>A row as a screen's tree has them: it says when its title changes, and a folder when its rows do.</summary>
    private sealed class WatchedNode(string name, bool isFolder = false) : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        public string Name
        {
            get;
            set
            {
                field = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
            }
        } = name;

        public ObservableCollection<WatchedNode>? Children { get; } = isFolder ? [] : null;
    }

    [Test]
    public async Task Rows_that_change_together_are_drawn_once()
    {
        await using var context = AppServices.NewContext();
        var folder = new WatchedNode("Breads", isFolder: true);
        var drawings = 0;
        var tree = context.Render<FolderTree<WatchedNode>>(parameters => parameters
            .Add(t => t.Roots, [folder])
            .Add(t => t.ChildrenOf, node => node.Children)
            .Add(t => t.IsExpanded, _ => true)
            .Add(t => t.SetExpanded, (_, _) => { })
            .Add(t => t.Selected, _selected)
            .Add(t => t.KeyOf, node => node.Name)
            .Add(t => t.RowTemplate, node =>
            {
                // The folder's row is drawn once each time the tree is.
                if (ReferenceEquals(node, folder))
                {
                    drawings++;
                }

                return $"<span class=\"title\">{node.Name}</span>";
            }));
        var before = drawings;

        // A refresh: the folder's rows arrive, and its title changes with their count.
        await tree.InvokeAsync(() =>
        {
            for (var i = 1; i <= 40; i++)
            {
                folder.Children!.Add(new WatchedNode($"Bread {i}"));
                folder.Name = $"Breads ({i})";
            }
        });

        await tree.WaitForAssertionAsync(() => tree.FindAll(".tree-row .title").Should().HaveCount(41));
        tree.Find(".tree-row .title").TextContent.Should().Be("Breads (40)");
        (drawings - before).Should().Be(1);
    }

    [Test]
    public async Task A_tree_left_is_let_go_though_its_folders_live_on()
    {
        await using var context = AppServices.NewContext();

        // The screen state's folders and rows, which outlive every list drawn from them.
        var folder = new WatchedNode("Breads", isFolder: true);
        folder.Children!.Add(new WatchedNode("Pandesal"));

        var left = context.ShowAndLeave<FolderTree<WatchedNode>>(
            parameters => parameters
                .Add(t => t.Roots, [folder])
                .Add(t => t.ChildrenOf, node => node.Children)
                .Add(t => t.IsExpanded, _ => true)
                .Add(t => t.SetExpanded, (_, _) => { })
                .Add(t => t.Selected, _selected)
                .Add(t => t.KeyOf, node => node.Name)
                .Add(t => t.RowTemplate, node => $"<span class=\"title\">{node.Name}</span>"),
            whileShown: tree => tree.FindAll(".tree-row").Should().HaveCount(2));

        // A refresh once the list has gone: a row arrives, and the folder's title changes with the count.
        await context.Renderer.Dispatcher.InvokeAsync(() =>
        {
            folder.Children!.Add(new WatchedNode("Asado Roll"));
            folder.Name = "Breads (2)";
        });

        left.IsCollected().Should().BeTrue("the folders outlive every visit to the list, and must hold on to none of the trees drawn from them");
        GC.KeepAlive(folder);
    }

    [Test]
    public async Task A_row_added_or_taken_at_the_top_is_drawn_until_the_tree_is_left()
    {
        await using var context = AppServices.NewContext();
        ObservableCollection<Node> roots = [_breads];
        var tree = context.Render<FolderTree<Node>>(parameters => parameters
            .Add(t => t.Roots, roots)
            .Add(t => t.ChildrenOf, node => node.Children)
            .Add(t => t.IsExpanded, node => node.IsExpanded)
            .Add(t => t.SetExpanded, (node, open) => node.IsExpanded = open)
            .Add(t => t.Selected, _selected)
            .Add(t => t.KeyOf, node => node.Name)
            .Add(t => t.RowTemplate, node => $"<span class=\"title\">{node.Name}</span>"));

        await tree.InvokeAsync(() => roots.Add(_cakes));
        await tree.WaitForAssertionAsync(() => Titles(tree).Should().Equal("Breads/", "Cakes/"));

        await tree.InvokeAsync(() => roots.Remove(_breads));
        await tree.WaitForAssertionAsync(() => Titles(tree).Should().Equal("Cakes/"));

        // Another list in its place is the one watched from then on.
        ObservableCollection<Node> others = [_breads];
        tree.Render(parameters => parameters.Add(t => t.Roots, others));
        await tree.InvokeAsync(() => others.Add(_cakes));
        await tree.WaitForAssertionAsync(() => Titles(tree).Should().Equal("Breads/", "Cakes/"));
        HandlersOf(roots).Should().Be(0);

        await context.DisposeComponentsAsync();
        HandlersOf(others).Should().Be(0, "the list outlives the tree");
    }

    private static int HandlersOf(ObservableCollection<Node> rows) =>
        (typeof(ObservableCollection<Node>).GetField("CollectionChanged", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(rows) as Delegate)?.GetInvocationList().Length ?? 0;

    [Test]
    public async Task Enter_opens_or_closes_the_folder_picked()
    {
        await using var context = AppServices.NewContext();
        var tree = Render(context);
        var list = tree.Find(".folder-tree");
        await list.KeyDownAsync(Key.Down);

        await list.KeyDownAsync(Key.Enter);
        _breads.IsExpanded.Should().BeTrue();

        await list.KeyDownAsync(Key.Enter);
        _breads.IsExpanded.Should().BeFalse();
    }

    [Test]
    public async Task A_row_being_named_isnt_dragged_and_the_keys_and_clicks_in_its_box_stay_there()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var pandesal = _breads.Children![1];
        var shortcuts = 0;
        var tree = context.Render<FolderTree<Node>>(parameters => parameters
            .Add(t => t.Roots, [_breads, _cakes])
            .Add(t => t.ChildrenOf, node => node.Children)
            .Add(t => t.IsExpanded, node => node.IsExpanded)
            .Add(t => t.SetExpanded, (node, open) => node.IsExpanded = open)
            .Add(t => t.Selected, _selected)
            .Add(t => t.KeyOf, node => node.Name)
            .Add(t => t.CanDrag, _ => true)
            .Add(t => t.IsEditing, node => node == pandesal)
            .Add(t => t.Shortcut, _ =>
            {
                shortcuts++;
                return null;
            })
            .Add(t => t.RowTemplate, node => builder =>
            {
                if (node == pandesal)
                {
                    builder.OpenComponent<TreeNameBox>(0);
                    builder.AddComponentParameter(1, nameof(TreeNameBox.InitialText), node.Name);
                    builder.AddComponentParameter(2, nameof(TreeNameBox.SettleTime), TimeSpan.Zero);
                    builder.CloseComponent();
                }
                else
                {
                    builder.AddMarkupContent(0, $"<span class=\"title\">{node.Name}</span>");
                }
            }));

        var row = tree.FindAll(".tree-row")[2];
        row.ClassList.Should().Contain("editing");
        row.HasAttribute("data-drag").Should().BeFalse("a row that can be dragged keeps the mouse from selecting its text");
        tree.FindAll(".tree-row")[1].GetAttribute("data-drag").Should().Be("true");
        tree.FindAll(".tree-row").Should().OnlyContain(r => r.GetAttribute("draggable") == "false", "the page's watch drags, not the browser");

        var input = tree.Find(".tree-row.editing input");
        await input.KeyDownAsync(Key.Down);
        await input.KeyDownAsync(Key.Home);
        await input.KeyDownAsync(new KeyboardEventArgs { Key = "F2" });
        await input.KeyDownAsync(new KeyboardEventArgs { Key = "v", CtrlKey = true });
        await input.KeyDownAsync(new KeyboardEventArgs { Key = "x", CtrlKey = true });
        _selected.Should().BeEmpty("the keys are the box's");
        shortcuts.Should().Be(0);

        await tree.FindAll(".tree-row")[2].ClickAsync(new MouseEventArgs());
        _selected.Should().BeEmpty("a click on the row being named, around its box, picks nothing either");

        _selected.Add(pandesal);
        await tree.Find(".folder-tree").KeyDownAsync(new KeyboardEventArgs { Key = "F2" });
        await tree.Find(".folder-tree").KeyDownAsync(new KeyboardEventArgs { Key = "v", CtrlKey = true });
        shortcuts.Should().Be(0, "F2 on the row being named renames nothing more, and Ctrl+V pastes into the box alone");
    }

    [Test]
    public async Task Ctrl_X_Ctrl_V_and_Esc_do_what_the_screen_gives_them()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var asked = new List<string>();
        var tree = context.Render<FolderTree<Node>>(parameters => parameters
            .Add(t => t.Roots, [_breads, _cakes])
            .Add(t => t.ChildrenOf, node => node.Children)
            .Add(t => t.IsExpanded, node => node.IsExpanded)
            .Add(t => t.SetExpanded, (node, open) => node.IsExpanded = open)
            .Add(t => t.Selected, _selected)
            .Add(t => t.KeyOf, node => node.Name)
            .Add(t => t.Shortcut, gesture =>
            {
                asked.Add(gesture);
                return null;
            })
            .Add(t => t.RowTemplate, node => $"<span class=\"title\">{node.Name}</span>"));
        _selected.Add(_breads.Children![1]);
        var list = tree.Find(".folder-tree");

        await list.KeyDownAsync(new KeyboardEventArgs { Key = "x", CtrlKey = true });
        await list.KeyDownAsync(new KeyboardEventArgs { Key = "V", CtrlKey = true });
        await list.KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        await list.KeyDownAsync(new KeyboardEventArgs { Key = "v", CtrlKey = true, ShiftKey = true });

        asked.Should().Equal("Ctrl+X", "Ctrl+V", "Esc");
    }

    [Test]
    public async Task A_drag_from_the_page_marks_what_it_drags_and_where_it_can_drop_and_drops_there()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var asado = _breads.Children![0];
        var pandesal = _breads.Children![1];
        List<(IReadOnlyList<Node> Dragged, Node? Target)> drops = [];
        var tree = context.Render<FolderTree<Node>>(parameters => parameters
            .Add(t => t.Roots, [_breads, _cakes])
            .Add(t => t.ChildrenOf, node => node.Children)
            .Add(t => t.IsExpanded, node => node.IsExpanded)
            .Add(t => t.SetExpanded, (node, open) => node.IsExpanded = open)
            .Add(t => t.Selected, _selected)
            .Add(t => t.KeyOf, node => node.Name.TrimEnd('/'))
            .Add(t => t.CanDrag, node => node.Children is null)
            .Add(t => t.CanDrop, (_, target) => target == _cakes)
            .Add(t => t.OnDrop, (dragged, target) =>
            {
                drops.Add((dragged, target));
                return Task.CompletedTask;
            })
            .Add(t => t.RowTemplate, node => $"<span class=\"title\">{node.Name}</span>"));
        var drags = new FolderTree<Node>.PageCalls(tree.Instance);
        string ClassOf(string id) => tree.Find("#" + id).GetAttribute("class")!;

        // Asado Roll picked with Pandesal, then Pandesal dragged: both go.
        _selected.AddRange([asado, pandesal]);
        (await drags.Start("tree-Pandesal")).Should().Be(2, "the page's ghost shows how many go");
        ClassOf("tree-Pandesal").Should().Contain("dragging");
        ClassOf("tree-Asado-Roll").Should().Contain("dragging");

        (await drags.Over("tree-Breads")).Should().BeFalse();
        ClassOf("tree-Breads").Should().NotContain("drop-target", "nothing can drop there");
        (await drags.Over("tree-Cakes")).Should().BeTrue("the page's ghost says where they would go");
        ClassOf("tree-Cakes").Should().Contain("drop-target");
        await drags.Over(null);
        ClassOf("tree-Cakes").Should().NotContain("drop-target", "the list's empty space is no row to mark");

        await drags.Drop("tree-Cakes");

        drops.Should().ContainSingle();
        drops[0].Dragged.Should().Equal(asado, pandesal);
        drops[0].Target.Should().BeSameAs(_cakes);
        tree.FindAll(".tree-row.dragging, .tree-row.drop-target").Should().BeEmpty();

        // A row outside the rows picked is picked alone and dragged alone; let go beside the list, it drops nothing.
        _selected.Clear();
        _selected.Add(pandesal);
        await drags.Start("tree-Asado-Roll");
        _selected.Should().Equal(asado);
        await drags.Over("tree-Cakes");
        await drags.Cancel();
        await drags.Drop("tree-Cakes");

        drops.Should().ContainSingle("a drag ended drops nothing more");
        tree.FindAll(".tree-row.dragging, .tree-row.drop-target").Should().BeEmpty();

        // A folder can't be dragged here, and a row gone since drops nothing.
        (await drags.Start("tree-Breads")).Should().Be(0, "nothing follows the pointer from a row that cannot be dragged");
        await drags.Drop("tree-Cakes");
        await drags.Start("tree-Gone");
        await drags.Drop("tree-Cakes");
        drops.Should().ContainSingle();
    }

    [Test]
    public async Task Rows_drop_on_the_empty_space_only_where_the_list_says_what_it_stands_for()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        List<Node?> drops = [];
        var tree = context.Render<FolderTree<Node>>(parameters => parameters
            .Add(t => t.Roots, [_breads, _cakes])
            .Add(t => t.ChildrenOf, node => node.Children)
            .Add(t => t.IsExpanded, node => node.IsExpanded)
            .Add(t => t.SetExpanded, (node, open) => node.IsExpanded = open)
            .Add(t => t.Selected, _selected)
            .Add(t => t.KeyOf, node => node.Name.TrimEnd('/'))
            .Add(t => t.CanDrag, node => node.Children is null)
            .Add(t => t.CanDrop, (_, _) => true)
            .Add(t => t.OnDrop, (_, target) =>
            {
                drops.Add(target);
                return Task.CompletedTask;
            })
            .Add(t => t.SpaceTitle, "Products")
            .Add(t => t.RowTemplate, node => $"<span class=\"title\">{node.Name}</span>"));
        var drags = new FolderTree<Node>.PageCalls(tree.Instance);
        bool IsMarked() => tree.Find(".folder-tree").HasAttribute("data-drop-space");
        tree.Find(".folder-tree").GetAttribute("data-space-title").Should().Be("Products", "the page's ghost names it");

        await drags.Start("tree-Pandesal");
        IsMarked().Should().BeFalse();
        (await drags.Over(null)).Should().BeTrue();
        IsMarked().Should().BeTrue();
        (await drags.Over("")).Should().BeFalse("beside the list is no place to drop");
        IsMarked().Should().BeFalse();
        await drags.Over(null);
        await drags.Drop(null);
        drops.Should().Equal((Node?)null);
        IsMarked().Should().BeFalse();

        // A row gone as the drop arrives isn't the empty space.
        await drags.Start("tree-Pandesal");
        await drags.Drop("tree-Gone");
        drops.Should().ContainSingle();

        // A list that doesn't say takes nothing there, though its rows would go.
        tree.Render(parameters => parameters.Add(t => t.SpaceTitle, null));
        await drags.Start("tree-Pandesal");
        (await drags.Over(null)).Should().BeFalse();
        await drags.Drop(null);
        drops.Should().ContainSingle();
    }

    /// <summary>What F2 runs, counted.</summary>
    private sealed class CountingCommand : System.Windows.Input.ICommand
    {
        public int Runs { get; private set; }

        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Runs++;
    }

    /// <summary>The tree, with a record's F2 counted and a slow second click's wait held until <paramref name="wait"/> ends.</summary>
    private IRenderedComponent<FolderTree<Node>> RenderRenaming(BunitContext context, CountingCommand rename, Task wait) =>
        context.Render<FolderTree<Node>>(parameters => parameters
            .Add(tree => tree.Roots, [_breads, _cakes])
            .Add(tree => tree.ChildrenOf, node => node.Children)
            .Add(tree => tree.IsExpanded, node => node.IsExpanded)
            .Add(tree => tree.SetExpanded, (node, open) => node.IsExpanded = open)
            .Add(tree => tree.Selected, _selected)
            .Add(tree => tree.KeyOf, node => node.Name)
            .Add(tree => tree.RowTemplate, node => $"<span class=\"title\">{node.Name}</span>")
            .Add(tree => tree.Shortcut, key => key == "F2" ? new TreeMenuItem("Rename", rename) : null)
            .Add(tree => tree.RenamesOnSecondClick, node => node.Children is null)
            .Add(tree => tree.SecondClickWait, cancellation => wait.WaitAsync(cancellation)));

    /// <summary>A tree that works as File Explorer's (OpensOnDoubleClick), whose rows all rename on a slow second click.</summary>
    private IRenderedComponent<FolderTree<Node>> RenderAsExplorer(BunitContext context, CountingCommand rename, Task wait)
    {
        var tree = RenderRenaming(context, rename, wait);
        tree.Render(parameters => parameters
            .Add(t => t.OpensOnDoubleClick, true)
            .Add(t => t.RenamesOnSecondClick, _ => true));
        return tree;
    }

    [Test]
    public async Task As_in_File_Explorer_a_click_picks_a_folder_and_a_double_click_opens_or_closes_it()
    {
        await using var context = AppServices.NewContext();
        var rename = new CountingCommand();
        var wait = new TaskCompletionSource();
        var tree = RenderAsExplorer(context, rename, wait.Task);

        await ClickRowAsync(tree, 0);
        _selected.Should().Equal(_breads);
        _breads.IsExpanded.Should().BeFalse("a click only picks it");

        // A double-click, as the page raises it: two clicks, the second's Detail 2, then the double-click itself.
        await ClickRowAsync(tree, 0);
        await ClickRowAsync(tree, 0, detail: 2);
        await tree.Find(".tree-row").DoubleClickAsync(new MouseEventArgs());
        _breads.IsExpanded.Should().BeTrue();
        await tree.Find(".folder-tree").KeyDownAsync(Key.Enter);
        _breads.IsExpanded.Should().BeFalse("Enter opens or closes it too");

        wait.SetResult();
        await tree.InvokeAsync(() => { });
        rename.Runs.Should().Be(0, "a double-click renames nothing");
    }

    [Test]
    public async Task As_in_File_Explorer_a_slow_second_click_on_a_folder_renames_it()
    {
        await using var context = AppServices.NewContext();
        var rename = new CountingCommand();
        var tree = RenderAsExplorer(context, rename, Task.CompletedTask);

        await ClickRowAsync(tree, 0);
        rename.Runs.Should().Be(0);
        await ClickRowAsync(tree, 0);

        await tree.WaitForAssertionAsync(() => rename.Runs.Should().Be(1));
        _breads.IsExpanded.Should().BeFalse();
    }

    [Test]
    public async Task As_in_File_Explorer_a_folders_arrow_opens_and_closes_it_without_picking_it()
    {
        await using var context = AppServices.NewContext();
        var tree = RenderAsExplorer(context, new CountingCommand(), Task.CompletedTask);
        _selected.Add(_cakes);
        AngleSharp.Dom.IElement Arrow() => tree.Find(".tree-expander");

        await Arrow().ClickAsync(new MouseEventArgs { Detail = 1 });
        _breads.IsExpanded.Should().BeTrue();
        _selected.Should().Equal(_cakes);

        // Two quick clicks close it and open it again: the double-click they make stops there, before the row's.
        await Arrow().ClickAsync(new MouseEventArgs { Detail = 1 });
        await Arrow().ClickAsync(new MouseEventArgs { Detail = 2 });
        Arrow().HasAttribute("blazor:ondblclick:stoppropagation").Should().BeTrue();
        _breads.IsExpanded.Should().BeTrue();

        // Closed over a row picked in it, it's picked instead: a row out of sight isn't left for Del to take.
        _selected.Clear();
        _selected.AddRange([_cakes, _breads.Children![1]]);
        await Arrow().ClickAsync(new MouseEventArgs { Detail = 1 });
        _selected.Should().Equal(_breads);

        tree.FindAll(".tree-expander")[1].HasAttribute("data-opens").Should().BeFalse("an empty folder has no arrow");
    }

    [Test]
    public async Task A_click_on_the_empty_space_picks_what_the_list_says_it_stands_for()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var top = new Node("Top/", _breads, _cakes);
        var tree = Render(context);

        await ClickSpaceAsync(tree);
        _selected.Should().BeEmpty("this list does not say");

        tree.Render(parameters => parameters.Add(t => t.SpaceNode, top));
        await tree.FindAll(".tree-row")[1].ClickAsync(new MouseEventArgs());
        _selected.Should().Equal([_breads.Children![0]], "a row's click is not the empty space's too");
        await ClickSpaceAsync(tree);
        _selected.Should().Equal(top);

        // It has no row: the arrows go to the first, and Enter opens nothing.
        await tree.Find(".folder-tree").KeyDownAsync(Key.Enter);
        top.IsExpanded.Should().BeFalse();
        await tree.Find(".folder-tree").KeyDownAsync(Key.Down);
        _selected.Should().Equal(_breads);

        // Ctrl+click picks rows, not one more beside the empty space.
        await ClickSpaceAsync(tree);
        await tree.FindAll(".tree-row")[2].ClickAsync(new MouseEventArgs { CtrlKey = true });
        _selected.Should().Equal(_breads.Children![1]);

        // Pressed on a row and let go below it, as text is dragged over in its name box: the browser gives the list the click.
        await tree.FindAll(".tree-row")[1].MouseDownAsync(new MouseEventArgs());
        await tree.Find(".folder-tree").ClickAsync(new MouseEventArgs());
        _selected.Should().Equal(_breads.Children![1]);

        // The box itself keeps its presses, so the one before counts for nothing: a click's, or the menu's.
        await ClickSpaceAsync(tree);
        await tree.FindAll(".tree-row")[2].ClickAsync(new MouseEventArgs());
        await tree.Find(".folder-tree").ClickAsync(new MouseEventArgs());
        _selected.Should().Equal(_breads.Children![1]);
        await tree.Find(".folder-tree").MouseDownAsync(new MouseEventArgs { Button = 2 });
        await tree.Find(".folder-tree").ContextMenuAsync(new MouseEventArgs { Button = 2 });
        await tree.FindAll(".tree-row")[2].ClickAsync(new MouseEventArgs());
        await tree.Find(".folder-tree").ClickAsync(new MouseEventArgs());
        _selected.Should().Equal(_breads.Children![1]);

        // A row missed with Ctrl or Shift held keeps the rows picked.
        foreach (var held in new[] { new MouseEventArgs { CtrlKey = true }, new MouseEventArgs { ShiftKey = true } })
        {
            await tree.Find(".folder-tree").MouseDownAsync(held);
            await tree.Find(".folder-tree").ClickAsync(held);
            _selected.Should().Equal(_breads.Children![1]);
        }
    }

    [Test]
    public async Task The_menu_key_opens_the_picked_rows_menu_and_a_right_click_below_the_rows_the_lists()
    {
        await using var context = AppServices.NewContext();
        List<Node?> asked = [];
        var top = new Node("Top/", _breads, _cakes);
        var tree = Render(context);
        tree.Render(parameters => parameters
            .Add(t => t.SpaceNode, top)
            .Add(t => t.MenuFor, node =>
            {
                asked.Add(node);
                return [];
            }));
        _selected.Add(_cakes);

        await tree.Find(".folder-tree").KeyDownAsync(new KeyboardEventArgs { Key = "F10", ShiftKey = true });
        await tree.Find(".folder-tree").ContextMenuAsync(new MouseEventArgs());
        await tree.Find(".folder-tree").KeyDownAsync(new KeyboardEventArgs { Key = "ContextMenu" });
        await tree.Find(".folder-tree").ContextMenuAsync(new MouseEventArgs());
        asked.Should().Equal(_cakes, _cakes);
        _selected.Should().Equal(_cakes);

        await tree.Find(".folder-tree").MouseDownAsync(new MouseEventArgs { Button = 2 });
        await tree.Find(".folder-tree").ContextMenuAsync(new MouseEventArgs { Button = 2 });
        asked.Should().Equal(_cakes, _cakes, null);
        _selected.Should().Equal(top);
    }

    private static async Task ClickSpaceAsync(IRenderedComponent<FolderTree<Node>> tree)
    {
        await tree.Find(".folder-tree").MouseDownAsync(new MouseEventArgs());
        await tree.Find(".folder-tree").ClickAsync(new MouseEventArgs());
    }

    private static Task ClickRowAsync(IRenderedComponent<FolderTree<Node>> tree, int row, long detail = 1) =>
        tree.FindAll(".tree-row")[row].ClickAsync(new MouseEventArgs { Detail = detail });

    [Test]
    public async Task A_slow_second_click_anywhere_on_the_picked_records_row_renames_it_once_the_wait_is_over()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var rename = new CountingCommand();
        var wait = new TaskCompletionSource();
        var tree = RenderRenaming(context, rename, wait.Task);

        // On the row, not only on its name text, which is short beside the row: on the text alone it worked now and then.
        await ClickRowAsync(tree, 1);
        _selected.Should().Equal(_breads.Children![0]);
        await ClickRowAsync(tree, 1);
        rename.Runs.Should().Be(0, "it waits, in case the click is a double-click's");

        wait.SetResult();

        await tree.WaitForAssertionAsync(() => rename.Runs.Should().Be(1));
    }

    [Test]
    public async Task A_double_click_a_key_or_a_folder_renames_nothing()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var rename = new CountingCommand();
        var wait = new TaskCompletionSource();
        var tree = RenderRenaming(context, rename, wait.Task);

        // A double-click's second click (Detail 2) calls the first's off, picked already or not (the user's choice).
        await ClickRowAsync(tree, 1);
        await ClickRowAsync(tree, 1, detail: 2);
        await ClickRowAsync(tree, 1);
        await ClickRowAsync(tree, 1, detail: 2);

        // A key pressed while a slow second click waits.
        await ClickRowAsync(tree, 1);
        await tree.Find(".folder-tree").KeyDownAsync(Key.Enter);

        // A folder's row twice, which opens and closes it.
        await ClickRowAsync(tree, 3);
        await ClickRowAsync(tree, 3);
        _cakes.IsExpanded.Should().BeFalse("a folder's clicks open and close it");

        wait.SetResult();
        await tree.InvokeAsync(() => { });

        rename.Runs.Should().Be(0);
    }

    /// <summary>
    /// A double-click whose second press comes just before the wait is over and its release just after: the press alone
    /// calls the rename off, or the name box opened under it and the folder didn't.
    /// </summary>
    [Test]
    public async Task A_press_while_a_slow_second_click_waits_renames_nothing()
    {
        await using var context = AppServices.NewContext();
        var rename = new CountingCommand();
        var wait = new TaskCompletionSource();
        var tree = RenderAsExplorer(context, rename, wait.Task);

        await ClickRowAsync(tree, 0);
        await ClickRowAsync(tree, 0);
        await tree.Find(".folder-tree").MouseDownAsync(new MouseEventArgs());
        wait.SetResult();
        await tree.InvokeAsync(() => { });
        await ClickRowAsync(tree, 0, detail: 2);
        await tree.Find(".tree-row").DoubleClickAsync(new MouseEventArgs());

        rename.Runs.Should().Be(0);
        _breads.IsExpanded.Should().BeTrue();
    }

    [Test]
    public async Task The_cursor_leaving_the_tree_while_a_slow_second_click_waits_renames_nothing()
    {
        await using var context = AppServices.NewContext();
        _breads.IsExpanded = true;
        var rename = new CountingCommand();
        var wait = new TaskCompletionSource();
        var tree = RenderRenaming(context, rename, wait.Task);

        // A field of the form clicked straight after the second click: the name box would take the cursor from it.
        await ClickRowAsync(tree, 1);
        await ClickRowAsync(tree, 1);
        await tree.Find(".folder-tree").FocusOutAsync(new());

        wait.SetResult();
        await tree.InvokeAsync(() => { });

        rename.Runs.Should().Be(0);
    }
}
