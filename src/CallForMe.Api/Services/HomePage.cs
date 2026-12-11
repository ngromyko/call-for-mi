using System.Text.RegularExpressions;

namespace CallForMe.Api.Services;

// The landing page lives at /welcome, for anyone who opens it. "/" is the app; only a new visitor is sent from there to
// /welcome, with the ad's tags. Everyone the app already knows, every address that asks the app for something, search
// engines and anything this rule is unsure about stay on "/", so no link ever breaks.
public static partial class HomePage
{
    public const string LandingUrl = "/welcome";
    private const string LandingFile = "/landing/index.html";
    // Set by the app when it starts (utils/address.js): for the visit, or for a year once someone has signed in.
    public const string AppCookie = "cfm_app";

    // Ad and share tags plus the landing's own language settings and an invite code. Any other parameter (a sign-in
    // coming back, a payment, ?call=, ?action=, ?app=1) is the app's business.
    [GeneratedRegex(@"^(utm_\w+|fbclid|gclid|gbraid|wbraid|gad_\w+|gcl_\w+|srsltid|ttclid|tt\w*|igsh\w*|igshid|mibextid|brid|twclid|yclid|msclkid|ref|fb_\w+|campaign_id|adset_id|ad_id|placement|site_source_name|_gl|lang|to|invite)$", RegexOptions.IgnoreCase)]
    private static partial Regex LandingParameter();

    public static bool SendsToLanding(HttpContext context)
    {
        var request = context.Request;
        return (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)) &&
               request.Path == "/" &&
               context.User.Identity?.IsAuthenticated != true &&
               !VisitSteps.IsRobot(request.Headers.UserAgent.ToString()) &&
               !request.Cookies.ContainsKey(AppCookie) &&
               request.Query.Keys.All(key => LandingParameter().IsMatch(key));
    }

    public static IApplicationBuilder UseHomePage(this IApplicationBuilder app, IWebHostEnvironment environment) =>
        app.Use((context, next) =>
        {
            var (request, response) = (context.Request, context.Response);
            // Without a built landing (the client not built yet) the app answers everywhere, as before.
            if (request.Path == LandingUrl || request.Path == LandingUrl + "/")
            {
                if (environment.WebRootFileProvider.GetFileInfo(LandingFile).Exists) request.Path = LandingFile;
            }
            else if (request.Path == "/")
            {
                response.Headers.Append("Vary", "Cookie");
                if (SendsToLanding(context) && environment.WebRootFileProvider.GetFileInfo(LandingFile).Exists)
                {
                    // The browser keeps what stands after "#": Telegram's Mini App data arrives there and the page
                    // itself passes it on to the app.
                    response.Headers.CacheControl = "no-store";
                    // home=1 tells the page that "/" was asked for: the installed app starts there and goes on to the app.
                    response.Redirect(LandingUrl + request.QueryString.Add("home", "1"));
                    return Task.CompletedTask;
                }
            }
            return next(context);
        });
}
