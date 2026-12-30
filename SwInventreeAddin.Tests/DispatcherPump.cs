using System.Threading.Tasks;
using System.Windows.Threading;

namespace SwInventreeAddin.Tests
{
    /// <summary>
    /// Runs this thread's dispatcher until a task that finishes off-thread, and marshals
    /// its result back here, completes. Rethrows the task's failure.
    /// </summary>
    internal static class DispatcherPump
    {
        internal static void UntilComplete(Task task)
        {
            var frame = new DispatcherFrame();
            _ = task.ContinueWith(_ => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
        }
    }
}
