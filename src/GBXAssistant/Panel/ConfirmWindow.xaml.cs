using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using GBXAssistant.Native;

namespace GBXAssistant.Panel
{
    /// <summary>Asks the user to approve a consequential action.</summary>
    public partial class ConfirmWindow : Window
    {
        private readonly TaskCompletionSource<bool> _tcs = new();
        private bool _closed;

        private ConfirmWindow(string action)
        {
            InitializeComponent();
            ActionText.Text = action;
            Closed += (_, _) => { _closed = true; _tcs.TrySetResult(false); };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Win32.SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, Win32.WDA_EXCLUDEFROMCAPTURE);
        }

        public static async Task<bool> AskAsync(string action, CancellationToken ct)
        {
            var w = new ConfirmWindow(action);
            using var reg = ct.Register(() => w.Dispatcher.BeginInvoke(new Action(() =>
            {
                w._tcs.TrySetResult(false);
                if (!w._closed) w.Close();
            })));
            w.Show();
            w.Activate();
            bool result = await w._tcs.Task;
            if (!w._closed) w.Close();
            ct.ThrowIfCancellationRequested();
            return result;
        }

        private void Allow_Click(object sender, RoutedEventArgs e)
        {
            _tcs.TrySetResult(true);
            if (!_closed) Close();
        }

        private void Deny_Click(object sender, RoutedEventArgs e)
        {
            _tcs.TrySetResult(false);
            if (!_closed) Close();
        }
    }
}
