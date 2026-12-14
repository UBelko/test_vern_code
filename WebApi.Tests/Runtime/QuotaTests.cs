using System.Net.Http.Headers;

namespace WebApi.Tests.Runtime;

[TestClass, TestCategory("Integration"), TestCategory("Quota")]
public sealed class QuotaTests : ClubScenario
{
    [TestMethod]
    public async Task TwoHostsShareOneAuthenticatedWindowAndExcludeHealth()
    {
        await using var a = new ApiApplicationFactory();
        await using var b = new ApiApplicationFactory();
        using var first = a.CreateClient();
        using var second = b.CreateClient();
        await Send(first, "/enrollments/bad", 401);
        second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");
        await Send(second, "/enrollments/0", 401);
        await Login(first);
        second.DefaultRequestHeaders.Authorization = first.DefaultRequestHeaders.Authorization;
        for (var i = 0; i < 30; i++)
        {
            await Send(first, "/enrollments/bad", 400);
            await Send(second, "/enrollments/0", 404);
        }
        await Send(first, "/enrollments", 429, new { classId = 0, seats = 1 }, "attempt");
        Assert.AreEqual("Healthy", await second.GetStringAsync("/health"));
        using var other = b.CreateClient();
        await Login(other);
        await Send(other, "/enrollments/0", 404);
    }
}
