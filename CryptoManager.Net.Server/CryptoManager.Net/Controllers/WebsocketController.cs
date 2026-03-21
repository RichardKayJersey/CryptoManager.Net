using CryptoManager.Net.Websockets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CryptoManager.Net.Controllers;

[ApiController]
public class WebsocketController(ILogger<WebsocketController> logger, WebsocketManager manager)
    : ControllerBase
{
    private readonly ILogger _logger = logger;

    [Route("/ws")]
    [AllowAnonymous]
    public async Task ConnectAsync()
    {
        if (HttpContext.WebSockets.IsWebSocketRequest)
        {
            using var webSocket = await HttpContext.WebSockets.AcceptWebSocketAsync();
            var socketFinishedTcs = new TaskCompletionSource();
            manager.AddConnection(webSocket, socketFinishedTcs);
            await socketFinishedTcs.Task;
        }
        else
        {
            HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
        }
    }
}
