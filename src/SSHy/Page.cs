using System.Threading.Tasks;
using Avalonia.Controls;

namespace SSHy;

// A view shown inside the main window in place of a separate dialog window.
// Open it with MainWindow.Open and await the result; Close(result) returns to the view below.
public class Page : UserControl
{
    readonly TaskCompletionSource<bool> _result = new();

    public Task<bool> Result => _result.Task;

    protected void Close(bool result) => _result.TrySetResult(result);

    protected Task<bool> Open(Page page) => ((MainWindow)TopLevel.GetTopLevel(this)!).Open(page);
}
