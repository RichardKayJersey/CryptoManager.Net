using System.Net.WebSockets;

namespace CryptoManager.Net.Websockets
{
    internal class WebsocketConnection(string id, WebSocket connection, TaskCompletionSource taskCompletionSource)
    {
        public string Id { get; set; } = id;
        public Task? ProcessTask { get; set; }
        public DateTime ConnectTime { get; set; } = DateTime.UtcNow;
        public WebSocket Connection { get; set; } = connection;
        public TaskCompletionSource TaskCompletionSource { get; set; } = taskCompletionSource;
        public int? UserId { get; set; }
    }
}
