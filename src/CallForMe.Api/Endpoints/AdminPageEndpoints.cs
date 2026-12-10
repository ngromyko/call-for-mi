using System.IO;
using CallForMe.Api.Contracts;
using CallForMe.Api.Models;
using CallForMe.Api.Services;

namespace CallForMe.Api.Endpoints;

public static class AdminPageEndpoints
{
    public static void MapAdminPageEndpoints(this WebApplication app)
    {
        var adminHtmlPath = Path.Combine(app.Environment.WebRootPath, "index.html");
        app.MapGet("/admin", () => File.Exists(adminHtmlPath)
            ? Results.File(adminHtmlPath, "text/html")
            : Results.Problem(
                title: "Admin page is unavailable",
                detail: "Не найден файл wwwroot/index.html.",
                statusCode: StatusCodes.Status500InternalServerError));
        app.MapGet("/admin.html", () => Results.Redirect("/admin", permanent: false));
        app.MapGet("/admin/{*path}", () => File.Exists(adminHtmlPath)
            ? Results.File(adminHtmlPath, "text/html")
            : Results.Problem(
                title: "Admin page is unavailable",
                detail: "Не найден файл wwwroot/index.html.",
                statusCode: StatusCodes.Status500InternalServerError));
        // Facebook's login page sends people back here with the token after "#"; the app reads it and opens a session.
        app.MapGet("/auth/facebook/callback", () => File.Exists(adminHtmlPath)
            ? Results.File(adminHtmlPath, "text/html")
            : Results.NotFound());
        // Google's own page (the way in from Instagram and Facebook) comes back here the same way.
        app.MapGet("/auth/google/callback", () => File.Exists(adminHtmlPath)
            ? Results.File(adminHtmlPath, "text/html")
            : Results.NotFound());
    }
}
