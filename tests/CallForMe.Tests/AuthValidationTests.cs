using CallForMe.Api.Endpoints;
using CallForMe.Api.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Xunit;

namespace CallForMe.Tests;

public class AuthValidationTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "secret")]
    [InlineData("   ", "secret")]
    [InlineData("admin", null)]
    [InlineData("admin", "")]
    [InlineData("nobody-here", null)]
    public void Login_or_register_without_a_username_or_password_is_a_400(string? username, string? password)
    {
        var result = AuthEndpoints.MissingCredentials(new AuthRequest(username!, password!), "Вход не удался");

        var problem = Assert.IsType<ProblemHttpResult>(result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
    }

    [Fact]
    public void Missing_password_answers_the_same_for_a_taken_and_a_free_username()
    {
        var taken = Assert.IsType<ProblemHttpResult>(AuthEndpoints.MissingCredentials(new AuthRequest("admin", null!), "Вход не удался"));
        var free = Assert.IsType<ProblemHttpResult>(AuthEndpoints.MissingCredentials(new AuthRequest("zzzzqa", null!), "Вход не удался"));

        Assert.Equal(taken.StatusCode, free.StatusCode);
        Assert.Equal(taken.ProblemDetails.Detail, free.ProblemDetails.Detail);
    }

    [Fact]
    public void A_full_request_goes_on_to_the_lookup()
    {
        Assert.Null(AuthEndpoints.MissingCredentials(new AuthRequest("someone", "secret"), "Вход не удался"));
    }

    [Fact]
    public void An_empty_body_is_a_400_too()
    {
        Assert.IsType<ProblemHttpResult>(AuthEndpoints.MissingCredentials(null, "Вход не удался"));
    }

    [Fact]
    public void A_missing_username_normalizes_to_empty_instead_of_crashing()
    {
        Assert.Equal("", SqliteUserRepository.NormalizeUsername(null));
        Assert.Equal("admin", SqliteUserRepository.NormalizeUsername("  Admin "));
    }

    [Fact]
    public void Balance_required_carries_a_code_and_the_price_for_the_site_to_word()
    {
        var problem = Assert.IsType<ProblemHttpResult>(CallEndpoints.BalanceRequired(0.5m, "fallback"));

        Assert.Equal(StatusCodes.Status402PaymentRequired, problem.StatusCode);
        Assert.Equal("balance_required", problem.ProblemDetails.Extensions["code"]);
        Assert.Equal(0.5m, problem.ProblemDetails.Extensions["price"]);
    }
}
