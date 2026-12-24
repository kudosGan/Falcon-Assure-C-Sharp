using System.Text.Json.Nodes;
using Falcon.Data;
using Microsoft.EntityFrameworkCore;

namespace Falcon.Api;

public static class Http
{
    public static IResult Csv(IReadOnlyList<string> fields, IEnumerable<JsonObject> records, string filename) =>
        Results.File(Documents.ToCsv(fields, records), "text/csv; charset=utf-8", filename);

    public static IResult Pdf(byte[] data, string filename) => Results.File(data, "application/pdf", filename);

    /// <summary>Reads an uploaded file, stopping just past the limit so an oversized one is refused.</summary>
    public static async Task<(string Name, byte[] Data)> ReadFileAsync(IFormCollection form, string field, int limit)
    {
        var file = form.Files.GetFile(field)
            ?? throw new ValidationException([new(["body", field], "Field required")]);
        await using var stream = file.OpenReadStream();
        var data = new byte[(int)Math.Min(file.Length, limit)];
        await stream.ReadExactlyAsync(data);
        return (file.FileName, data);
    }

    public static async Task<IFormCollection> ReadFormAsync(HttpRequest request)
    {
        if (!request.HasFormContentType)
        {
            throw new ValidationException([new(["body"], "Expected a multipart form")]);
        }
        try
        {
            return await request.ReadFormAsync();
        }
        catch (InvalidDataException)
        {
            throw new ApiException(413, "The upload is too large");
        }
    }

    /// <summary>Turns refusals and database conflicts into the contract's {"detail": ...} answers.</summary>
    public static IApplicationBuilder UseApiErrors(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        try
        {
            await next(context);
        }
        catch (Exception error) when (!context.Response.HasStarted)
        {
            var (status, detail) = error switch
            {
                ApiException e => (e.Status, (object)e.Message),
                ValidationException e => (422, e.Errors),
                BadHttpRequestException { StatusCode: 413 } => (413, "The upload is too large"),
                BadHttpRequestException => (422, "The request is not valid"),
                _ when Lookups.IsConflict(error) || error is DbUpdateConcurrencyException =>
                    (409, "The change conflicts with existing data"),
                _ => (500, "Something went wrong"),
            };
            if (status is 500 or 409)
            {
                context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("falcon.api")
                    .Log(status == 500 ? LogLevel.Error : LogLevel.Warning, error, "{Method} {Path} failed",
                        context.Request.Method, context.Request.Path.Value);
            }
            context.Response.StatusCode = status;
            await context.Response.WriteAsJsonAsync(new { detail }, Json.Options);
        }
    });
}
