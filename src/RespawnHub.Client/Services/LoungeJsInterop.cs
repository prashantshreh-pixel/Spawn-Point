using Microsoft.JSInterop;

namespace RespawnHub.Client.Services;

public sealed class LoungeJsInterop
{
    private readonly IJSRuntime _js;

    public LoungeJsInterop(IJSRuntime js)
    {
        _js = js;
    }

    public async Task PlayChimeAsync(string kind)
    {
        try
        {
            await _js.InvokeVoidAsync("playChime", kind);
        }
        catch
        {
            // Ignore audio playback errors when browser blocks autoplay or JS isn't ready.
        }
    }

    public async Task UnlockAudioAsync()
    {
        try
        {
            await _js.InvokeVoidAsync("respawnLounge.unlockAudio");
        }
        catch
        {
            // Safe no-op.
        }
    }

    public async Task TriggerPrintAsync()
    {
        try
        {
            await _js.InvokeVoidAsync("triggerPrint");
        }
        catch
        {
            // Safe no-op.
        }
    }

    public async Task<bool> CopyToClipboardAsync(string text)
    {
        try
        {
            return await _js.InvokeAsync<bool>("respawnLounge.copyToClipboard", text);
        }
        catch
        {
            return false;
        }
    }
}
