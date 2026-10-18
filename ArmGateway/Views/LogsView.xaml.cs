using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Threading;

namespace ArmGateway.Views
{
    public partial class LogsView : System.Windows.Controls.UserControl
    {
        public LogsView()
        {
            InitializeComponent();
            Loaded += (_, _) => Hook();
            Unloaded += (_, _) => Unhook();
        }

        private NotifyCollectionChangedEventHandler? _handler;

        private void Hook()
        {
            if (DataContext is ViewModels.LogsViewModel vm)
            {
                _handler = (_, e) =>
                {
                    if (e.Action == NotifyCollectionChangedAction.Add && LogListBox.Items.Count > 0)
                    {
                        Dispatcher.BeginInvoke(new System.Action(() =>
                        {
                            LogListBox.ScrollIntoView(LogListBox.Items[LogListBox.Items.Count - 1]);
                        }), DispatcherPriority.Background);
                    }
                };
                vm.Entries.CollectionChanged += _handler;
            }
        }

        private void Unhook()
        {
            if (DataContext is ViewModels.LogsViewModel vm && _handler != null)
            {
                vm.Entries.CollectionChanged -= _handler;
                _handler = null;
            }
        }
    }
}