using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using TinapayanRMS.Components.Shared;

namespace TinapayanRMS.Components.Tests.Shared;

/// <summary>
/// A table's cell handlers are made once for each row and cell and kept: the same callback each drawing, so Blazor takes a
/// cell's parameters as unchanged and leaves it alone, and the handler sets its own row's value.
/// </summary>
public class RowHandlersTests
{
    [Test]
    public void A_row_and_cell_get_the_same_callback_each_drawing_and_another_row_or_cell_its_own()
    {
        var handlers = new RowHandlers(new Receiver());
        Row first = new(), second = new();

        var name = handlers.Of(first, nameof(Row.Name), static (Row r, string v) => r.Name = v);

        handlers.Of(first, nameof(Row.Name), static (Row r, string v) => r.Name = v).Should().Be(name, "Blazor compares the receiver and the delegate");
        handlers.Of(second, nameof(Row.Name), static (Row r, string v) => r.Name = v).Should().NotBe(name);
        handlers.Of(first, nameof(Row.Note), static (Row r, string v) => r.Note = v).Should().NotBe(name);
    }

    [Test]
    public async Task A_callback_sets_its_own_rows_value_and_tells_the_receiver()
    {
        var receiver = new Receiver();
        var handlers = new RowHandlers(receiver);
        Row first = new(), second = new();

        await handlers.Of(second, nameof(Row.Name), static (Row r, string v) => r.Name = v).InvokeAsync("Breads");

        (first.Name, second.Name).Should().Be((null, "Breads"));
        receiver.Handled.Should().Be(1, "the component whose markup the cell is in is drawn again, as with a lambda");
    }

    private sealed class Row
    {
        public string? Name { get; set; }

        public string? Note { get; set; }
    }

    private sealed class Receiver : IHandleEvent
    {
        public int Handled { get; private set; }

        public Task HandleEventAsync(EventCallbackWorkItem item, object? arg)
        {
            Handled++;
            return item.InvokeAsync(arg);
        }
    }
}
