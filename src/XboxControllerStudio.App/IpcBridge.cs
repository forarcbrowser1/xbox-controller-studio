using System.Text.Json;

namespace XboxControllerStudio.App;

public sealed class IpcBridge
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private readonly AppController _controller;
    private readonly Action<string> _postJson;

    public IpcBridge(AppController controller, Action<string> postJson)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _postJson = postJson ?? throw new ArgumentNullException(nameof(postJson));
        _controller.AttachEmitter(EmitEvent);
    }

    public void HandleIncomingMessage(string rawMessage)
    {
        if (string.IsNullOrWhiteSpace(rawMessage))
        {
            return;
        }

        try
        {
            string json = rawMessage.Trim();
            // Handle WebView2 WebMessageAsJson when JS calls postMessage(JSON.stringify(obj))
            if (json.StartsWith('"'))
            {
                string? unwrapped = JsonSerializer.Deserialize<string>(json, JsonOptions);
                if (string.IsNullOrWhiteSpace(unwrapped))
                {
                    return;
                }

                json = unwrapped;
            }

            var envelope = JsonSerializer.Deserialize<IpcIncomingEnvelope>(json, JsonOptions);
            if (envelope == null || string.IsNullOrWhiteSpace(envelope.Type))
            {
                return;
            }

            _controller.HandleCommand(envelope.Type, envelope.Payload, JsonOptions);
        }
        catch (Exception ex)
        {
            EmitEvent("toast", new ToastPayload
            {
                Level = "error",
                Title = "IPC Message Error",
                Message = ex.Message
            });
        }
    }

    public void EmitEvent(string type, object payload)
    {
        var envelope = new IpcOutgoingEnvelope<object>
        {
            Type = type,
            Payload = payload
        };

        string json = JsonSerializer.Serialize(envelope, JsonOptions);
        _postJson(json);
    }
}
