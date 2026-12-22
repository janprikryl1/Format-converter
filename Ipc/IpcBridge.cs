using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AnyFormat.Models;
using Photino.NET;

namespace AnyFormat.Ipc;

/// <summary>
/// Jediná cesta mezi C# a webovým UI. Jmenné konvence řeší serializátor
/// (C# PascalCase ↔ JavaScript camelCase), takže se v modelech neopakují atributy.
/// </summary>
public sealed class IpcBridge
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly PhotinoWindow _window;

    public IpcBridge(PhotinoWindow window)
    {
        _window = window;
    }

    public void Send(string action, object? data = null) =>
        Dispatch(new IpcResponse { Action = action, Data = data });

    public void SendError(string action, string error) =>
        Dispatch(new IpcResponse { Action = action, Success = false, Error = error });

    private void Dispatch(IpcResponse response)
    {
        var json = JsonSerializer.Serialize(response, JsonOptions);

        try
        {
            // Zprávy vznikají i na pracovních vláknech; do okna smí jen vlákno UI.
            _window.Invoke(() => _window.SendWebMessage(json));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Zprávu {response.Action} nebylo možné doručit do UI: {ex.Message}");
        }
    }

    public static T? Deserialize<T>(JsonElement? data) where T : class =>
        data is null ? null : data.Value.Deserialize<T>(JsonOptions);
}
