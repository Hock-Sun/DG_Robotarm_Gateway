using System.Windows.Controls;
using ArmGateway.ViewModels;

namespace ArmGateway.Views
{
    public partial class ActionsView : System.Windows.Controls.UserControl
    {
        public ActionsView()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 当用户切换动作的"目标机械臂"时，ActionConfig.ArmId 变化没有 INPC 通知，
        /// 所以在这里挂 SelectionChanged 事件，调用 VM 重新解析模板 + 参数行。
        /// </summary>
        private void ArmSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DataContext is ActionsViewModel vm)
            {
                vm.RebuildForCurrentArm();
                vm.RebuildStepViewModels();
            }
        }
    }
}
