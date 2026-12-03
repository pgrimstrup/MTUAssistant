using MTU.Core.Data;

namespace MTUAssistant.Services;

/// <summary>Downloads of the data files, linked from the Sector Data page. Like every endpoint
/// they fall under the Admin fallback policy. Uploads go through the page itself.</summary>
public static class DataFileEndpoints
{
    public static void MapDataFiles(this WebApplication app)
    {
        app.MapGet(
            "/api/data-files/charted-space",
            (DataFileTransfer transfer, HttpContext context, CancellationToken cancellation) =>
                DownloadAsync(transfer, context, DataFileKind.ChartedSpace, null, cancellation)
        );
        app.MapGet(
            "/api/data-files/core-data",
            (DataFileTransfer transfer, HttpContext context, CancellationToken cancellation) =>
                DownloadAsync(transfer, context, DataFileKind.CoreData, null, cancellation)
        );
        app.MapGet(
            "/api/data-files/campaigns/{campaignId:int}",
            (
                int campaignId,
                DataFileTransfer transfer,
                HttpContext context,
                CancellationToken cancellation
            ) => DownloadAsync(transfer, context, DataFileKind.Campaign, campaignId, cancellation)
        );
    }

    private static async Task<IResult> DownloadAsync(
        DataFileTransfer transfer,
        HttpContext context,
        DataFileKind kind,
        int? campaignId,
        CancellationToken cancellation
    )
    {
        DataFileCopy copy;
        try
        {
            copy = await transfer.OpenCopyAsync(kind, campaignId, cancellation);
        }
        catch (ArgumentException)
        {
            return Results.NotFound();
        }
        // Always the file as it is now, never a browser's or proxy's earlier copy.
        context.Response.Headers.CacheControl = "no-store";
        return Results.File(copy.Stream, "application/octet-stream", copy.FileName);
    }
}
