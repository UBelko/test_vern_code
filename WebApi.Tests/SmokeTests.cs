using System.Net;
using System.Net.Http.Json;
using WebApi.Auth;

namespace WebApi.Tests;

[TestClass]
public sealed class SmokeTests
{
    [TestMethod]
    public async Task OriginalHealthAndLoginRemainAvailable()
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        Assert.AreEqual("Healthy", await client.GetStringAsync("/health"));
        var email = "user001@club.test";
        using var denied = await client.PostAsJsonAsync("/auth/login", new { email, password = "wrong" });
        Assert.AreEqual(HttpStatusCode.Unauthorized, denied.StatusCode);
        using var login = await client.PostAsJsonAsync("/auth/login", new
        {
            email,
            password = DataAccessLayer.Seeding.DatabaseSeeder.DefaultPassword
        });
        login.EnsureSuccessStatusCode();
        Assert.IsFalse(string.IsNullOrEmpty((await login.Content.ReadFromJsonAsync<LoginResponse>())?.AccessToken));
    }
}
