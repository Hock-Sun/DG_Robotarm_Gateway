using System.Collections.ObjectModel;
using ArmGateway.Models;
using ArmGateway.Services;

namespace ArmGateway.ViewModels
{
    /// <summary>
    /// 日志页 ViewModel
    /// </summary>
    public class LogsViewModel : BaseViewModel
    {
        private readonly LogService _logService;

        public ObservableCollection<LogEntry> Entries => _logService.Entries;

        public RelayCommand ClearCommand { get; }

        public LogsViewModel(LogService logService)
        {
            _logService = logService;
            ClearCommand = new RelayCommand(_ => _logService.Clear());
        }
    }
}