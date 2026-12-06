using Notrelix.Application.Features.Documents.Collab.Services;

namespace Notrelix.API.Collab;

public static class CollabRequestBody
{
    /// <summary>The body bytes, or null when it is larger than the 8 MiB the server stores for one page.</summary>
    public static async Task<byte[]?> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > CollabLimits.MaxStateBytes) return null;
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await request.Body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > CollabLimits.MaxStateBytes) return null;
            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
