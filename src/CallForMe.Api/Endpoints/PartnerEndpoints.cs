using System.Globalization;
using System.Net;
using System.Text;
using CallForMe.Api.Options;
using CallForMe.Api.Services;
using Microsoft.Extensions.Options;
using static CallForMe.Api.Endpoints.EndpointHelpers;

namespace CallForMe.Api.Endpoints;

public sealed record CreatePartnerRequest(string Name, string Code, decimal Percent);

public sealed record UpdatePartnerRequest(bool? Active, decimal? Percent);

public sealed record PartnerPayoutRequest(decimal Amount, string? Note);

public static class PartnerEndpoints
{
    public static void MapPartnerEndpoints(this WebApplication app)
    {
        app.MapGet("/api/admin/partners", async (HttpRequest request, IOptionsMonitor<AdminOptions> admin, PartnerService partners, CancellationToken cancellationToken) =>
            !IsAdmin(request, admin.CurrentValue) ? AdminRequired() : Results.Ok(await partners.ListAsync(cancellationToken)));

        app.MapPost("/api/admin/partners", async (CreatePartnerRequest body, HttpRequest request, IOptionsMonitor<AdminOptions> admin, PartnerService partners, CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            var (partner, error) = await partners.CreateAsync(body.Name, body.Code, body.Percent, cancellationToken);
            return partner is null ? Results.BadRequest(new { error }) : Results.Ok(partner);
        });

        app.MapPatch("/api/admin/partners/{id:guid}", async (Guid id, UpdatePartnerRequest body, HttpRequest request, IOptionsMonitor<AdminOptions> admin, PartnerService partners, CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return await partners.UpdateAsync(id, body.Active, body.Percent, cancellationToken) is { } partner ? Results.Ok(partner) : Results.NotFound();
        });

        app.MapPost("/api/admin/partners/{id:guid}/payouts", async (Guid id, PartnerPayoutRequest body, HttpRequest request, IOptionsMonitor<AdminOptions> admin, PartnerService partners, CancellationToken cancellationToken) =>
        {
            if (!IsAdmin(request, admin.CurrentValue))
            {
                return AdminRequired();
            }

            return await partners.AddPayoutAsync(id, decimal.Round(body.Amount, 2), body.Note, cancellationToken) is { } partner
                ? Results.Ok(partner)
                : Results.BadRequest(new { error = "Проверьте сумму выплаты." });
        });

        // The partner's own page, by the secret link the admin gives them: what their clients paid and what is owed.
        app.MapGet("/partner/{token}", async (string token, HttpContext context, PartnerService partners, CancellationToken cancellationToken) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers["X-Robots-Tag"] = "noindex";
            var partner = await partners.FindByTokenAsync(token, cancellationToken);
            if (partner is null)
            {
                return Results.NotFound();
            }

            var site = $"{context.Request.Scheme}://{context.Request.Host}";
            return Results.Content(RenderPage(partner, site), "text/html; charset=utf-8");
        });
    }

    private static string RenderPage(PartnerReport partner, string site)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        static string Usd(decimal value) => (value < 0 ? "−$" : "$") + Math.Abs(value).ToString("0.00", CultureInfo.InvariantCulture);
        static string Day(DateTimeOffset value) => value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

        var link = $"{site}/?invite={partner.Code}";
        var rows = new StringBuilder();
        foreach (var client in partner.Clients.Reverse())
        {
            rows.Append($"<tr><td>{E(client.Label)}</td><td>{Day(client.JoinedAt)}</td><td>{Usd(client.Paid)}</td><td>{client.Calls}</td><td>{Usd(client.Spent)}</td><td>{Usd(client.Share)}</td></tr>");
        }

        var payouts = new StringBuilder();
        foreach (var payout in partner.Payouts)
        {
            payouts.Append($"<tr><td>{Day(payout.CreatedAt)}</td><td>{Usd(payout.Amount)}</td><td>{E(payout.Note ?? "")}</td></tr>");
        }

        var percent = partner.Percent.ToString("0.##", CultureInfo.InvariantCulture);
        return $$"""
            <!DOCTYPE html>
            <html lang="ru">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <meta name="robots" content="noindex">
            <title>Партнёр · {{E(partner.Name)}}</title>
            <style>
              body { margin: 0; font: 15px/1.5 system-ui, -apple-system, "Segoe UI", sans-serif; color: #1d2330; background: #f5f6f8; }
              main { max-width: 760px; margin: 0 auto; padding: 28px 18px 48px; }
              h1 { font-size: 22px; margin: 0 0 4px; }
              h2 { font-size: 16px; margin: 28px 0 10px; }
              p.muted { color: #6b7280; margin: 0; }
              .link { display: flex; gap: 8px; margin-top: 18px; }
              .link input { flex: 1; min-width: 0; padding: 10px 12px; border: 1px solid #d5d9e0; border-radius: 10px; font: inherit; background: #fff; }
              .link button { padding: 10px 14px; border: 0; border-radius: 10px; background: #1d2330; color: #fff; font: inherit; cursor: pointer; }
              .stats { display: grid; grid-template-columns: repeat(auto-fit, minmax(150px, 1fr)); gap: 10px; margin-top: 18px; }
              .stat { background: #fff; border: 1px solid #e5e7eb; border-radius: 12px; padding: 12px 14px; }
              .stat span { display: block; color: #6b7280; font-size: 12px; }
              .stat strong { font-size: 20px; font-variant-numeric: tabular-nums; }
              .stat.due strong { color: #0f7b3f; }
              table { width: 100%; border-collapse: collapse; background: #fff; border: 1px solid #e5e7eb; border-radius: 12px; overflow: hidden; font-variant-numeric: tabular-nums; }
              th, td { text-align: left; padding: 9px 12px; border-bottom: 1px solid #eef0f3; }
              th { font-size: 12px; color: #6b7280; font-weight: 600; }
              tr:last-child td { border-bottom: 0; }
              .empty { color: #6b7280; background: #fff; border: 1px dashed #d5d9e0; border-radius: 12px; padding: 14px; }
            </style>
            </head>
            <body>
            <main>
              <h1>{{E(partner.Name)}}</h1>
              <p class="muted">Ваша доля — {{percent}}% нашей прибыли со звонков клиентов, которые зарегистрировались по вашей ссылке. Начисляется по мере того, как клиенты звонят, и только за звонки, оплаченные реальными деньгами (бонусы и промокоды не считаются).{{(partner.Active ? "" : " Ссылка сейчас выключена.")}}</p>
              <div class="link">
                <input id="link" readonly value="{{E(link)}}" onclick="this.select()">
                <button type="button" onclick="navigator.clipboard.writeText(document.getElementById('link').value).then(()=>{this.textContent='Скопировано'})">Копировать</button>
              </div>
              <div class="stats">
                <div class="stat"><span>Зарегистрировались</span><strong>{{partner.SignedUp}}</strong></div>
                <div class="stat"><span>Пополнили баланс</span><strong>{{partner.Paying}}</strong></div>
                <div class="stat"><span>Сумма пополнений</span><strong>{{Usd(partner.Paid)}}</strong></div>
                <div class="stat"><span>Потрачено на звонки</span><strong>{{Usd(partner.Spent)}}</strong></div>
                <div class="stat"><span>Начислено вам</span><strong>{{Usd(partner.Earned)}}</strong></div>
                <div class="stat"><span>Выплачено</span><strong>{{Usd(partner.PaidOut)}}</strong></div>
                <div class="stat due"><span>{{(partner.Due < 0 ? "Выплачено авансом" : "К выплате")}}</span><strong>{{Usd(partner.Due)}}</strong></div>
              </div>
              <h2>Клиенты</h2>
              {{(rows.Length == 0
                  ? "<div class=\"empty\">По ссылке пока никто не зарегистрировался.</div>"
                  : $"<table><thead><tr><th>Клиент</th><th>Регистрация</th><th>Пополнил</th><th>Звонков</th><th>Потратил</th><th>Ваша доля</th></tr></thead><tbody>{rows}</tbody></table>")}}
              <h2>Выплаты</h2>
              {{(payouts.Length == 0
                  ? "<div class=\"empty\">Выплат пока не было.</div>"
                  : $"<table><thead><tr><th>Дата</th><th>Сумма</th><th>Комментарий</th></tr></thead><tbody>{payouts}</tbody></table>")}}
            </main>
            </body>
            </html>
            """;
    }
}
