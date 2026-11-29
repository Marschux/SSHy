using System.Threading.Tasks;
using Avalonia.Controls;

namespace SSHy;

// A view shown inside the main window in place of a separate dialog window.
// Open it with MainWindow.Open and await the result; Close(result) returns to the view below.
public class Page : UserControl
{
    // Async continuations: the page closes after the key or click that closed it is fully handled.
    readonly TaskCompletionSource<bool> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<bool> Result => _result.Task;

    protected void Close(bool result) => _result.TrySetResult(result);

    public void Back() => Close(false);

    protected Task<bool> Open(Page page) => ((MainWindow)TopLevel.GetTopLevel(this)!).Open(page);
}
