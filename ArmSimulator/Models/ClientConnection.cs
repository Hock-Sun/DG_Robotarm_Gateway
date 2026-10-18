using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Net.Sockets;
using Newtonsoft.Json;

namespace ArmSimulator.Models
{
    /// <summary>
    /// 运行时客户端连接信息（不持久化）
    /// </summary>
    public class ClientConnection : INotifyPropertyChanged
    {
        public string Id { get; } = Guid.NewGuid().ToString("N").Substring(0, 8);

        public TcpClient Tcp { get; }
        public string RemoteEndPoint { get; }
        public DateTime ConnectedAt { get; } = DateTime.Now;

        private int _bytesReceived;
        private int _bytesSent;
        private int _framesReceived;
        private int _framesSent;

        public int BytesReceived
        {
            get => _bytesReceived;
            set { if (_bytesReceived != value) { _bytesReceived = value; OnPropertyChanged(); OnPropertyChanged(nameof(TrafficSummary)); } }
        }
        public int BytesSent
        {
            get => _bytesSent;
            set { if (_bytesSent != value) { _bytesSent = value; OnPropertyChanged(); OnPropertyChanged(nameof(TrafficSummary)); } }
        }
        public int FramesReceived
        {
            get => _framesReceived;
            set { if (_framesReceived != value) { _framesReceived = value; OnPropertyChanged(); } }
        }
        public int FramesSent
        {
            get => _framesSent;
            set { if (_framesSent != value) { _framesSent = value; OnPropertyChanged(); } }
        }

        [JsonIgnore]
        public string ConnectedAtText => ConnectedAt.ToString("HH:mm:ss");

        [JsonIgnore]
        public string TrafficSummary => $"↓{BytesReceived} B / ↑{BytesSent} B";

        public ClientConnection(TcpClient tcp)
        {
            Tcp = tcp;
            try
            {
                RemoteEndPoint = tcp.Client.RemoteEndPoint?.ToString() ?? "?";
            }
            catch { RemoteEndPoint = "?"; }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        protected void OnPropertyChanged([CallerMemberName] string? n = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}
