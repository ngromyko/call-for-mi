using System.Text.RegularExpressions;

namespace CallForMe.Api.Services;

// What "/" shows. A new visitor gets the landing page; everyone the app already knows, and every address that asks
// the app for something, gets the app. Anything this rule is unsure about goes to the app, so no link ever breaks.
public static partial class HomePage
{
    public const string LandingPath = "/landing/index.html";
    // Set by the app when it starts (utils/address.js): for the visit, or for a year once someone has signed in.
    public const string AppCookie = "cfm_app";
    // Tells the service worker which page it got, so the landing never replaces the app's saved copy.
    public const string PageHeader = "X-CFM-Page";

    // Ad and share tags plus the landing's own language settings and an invite code. Any other parameter (a sign-in
    // coming back, a payment, ?call=, ?action=, ?app=1) is the app's business.
    [GeneratedRegex(@"^(utm_\w+|fbclid|gclid|gbraid|wbraid|gad_\w+|gcl_\w+|srsltid|ttclid|tt\w*|igsh\w*|igshid|mibextid|brid|twclid|yclid|msclkid|ref|fb_\w+|campaign_id|adset_id|ad_id|placement|site_source_name|_gl|lang|to|invite)$", RegexOptions.IgnoreCase)]
    private static partial Regex LandingParameter();

    public static bool ShowsLanding(HttpContext context)
    {
        var request = context.Request;
        return (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)) &&
               request.Path == "/" &&
               context.User.Identity?.IsAuthenticated != true &&
               !request.Cookies.ContainsKey(AppCookie) &&
               request.Query.Keys.All(key => LandingParameter().IsMatch(key));
    }

    public static IApplicationBuilder UseHomePage(this IApplicationBuilder app, IWebHostEnvironment environment) =>
        app.Use((context, next) =>
        {
            if (context.Request.Path == "/")
            {
                context.Response.Headers.Append("Vary", "Cookie");
                // Without a built landing (the client not built yet) the app answers as before.
                if (ShowsLanding(context) && environment.WebRootFileProvider.GetFileInfo(LandingPath).Exists)
                {
                    context.Response.Headers[PageHeader] = "landing";
                    context.Request.Path = LandingPath;
                }
            }
            return next(context);
        });
}
