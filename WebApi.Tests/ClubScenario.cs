using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using DataAccessLayer;
using DataAccessLayer.Bookings;
using DataAccessLayer.Entities;
using DataAccessLayer.Seeding;
using Microsoft.EntityFrameworkCore;

namespace WebApi.Tests;

public abstract class ClubScenario
{
    [TestInitialize]
    public Task StartServicesAsync() => TestDatabase.EnsureStartedAsync();

    protected sealed class Factory(DbContextOptions<ClubDbContext> options) : IDbContextFactory<ClubDbContext>
    {
        public ClubDbContext CreateDbContext() => new(options);
    }

    protected static BookingTransactions Transactions(DbContextOptions<ClubDbContext>? options = null) =>
        new(new Factory(options ?? new DbContextOptionsBuilder<ClubDbContext>().UseNpgsql(TestDatabase.PostgresConnectionString).Options));

    protected static ClubDbContext OpenDatabase() =>
        new(new DbContextOptionsBuilder<ClubDbContext>().UseNpgsql(TestDatabase.PostgresConnectionString).Options);

    protected static async Task<long> NewClass(int capacity = 4, DateTime? start = null, bool cancelled = false)
    {
        await using var db = OpenDatabase();
        var lesson = new Class
        {
            Room = new Room { Name = Guid.NewGuid().ToString() },
            Title = "Swimming",
            StartsAt = start ?? DateTime.UtcNow.Date.AddDays(40),
            DurationMinutes = 45,
            Capacity = capacity,
            IsCancelled = cancelled
        };
        db.Classes.Add(lesson);
        await db.SaveChangesAsync();
        return lesson.Id;
    }

    protected static async Task<long> Login(HttpClient client, int visits = 5, string role = "user")
    {
        await using var db = OpenDatabase();
        var email = $"{Guid.NewGuid():N}@club.test";
        var user = new User
        {
            Email = email,
            Role = role,
            CreatedAt = DateTime.UtcNow,
            PasswordHash = await db.Users.Select(x => x.PasswordHash).FirstAsync()
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        db.Passes.Add(new Pass
        {
            UserId = user.Id,
            RemainingVisits = visits,
            ValidUntil = DateOnly.FromDateTime(DateTime.UtcNow)
        });
        await db.SaveChangesAsync();
        using var response = await client.PostAsJsonAsync("/auth/login", new { email, password = DatabaseSeeder.DefaultPassword });
        response.EnsureSuccessStatusCode();
        var token = (await response.Content.ReadFromJsonAsync<JsonObject>())!["accessToken"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return user.Id;
    }

    protected static async Task<JsonObject> Send(HttpClient client, string path, int expected = 200,
        object? body = null, string? key = null, bool post = false)
    {
        using var request = new HttpRequestMessage(post || body != null ? HttpMethod.Post : HttpMethod.Get, path);
        if (body != null)
            request.Content = JsonContent.Create(body);
        if (key != null)
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        Assert.AreEqual(expected, (int)response.StatusCode, $"{path} {text}");
        if (expected is 401 or 403)
        {
            Assert.AreEqual(string.Empty, text, path);
            return new JsonObject();
        }
        Assert.AreEqual(expected >= 400 ? "application/problem+json" : "application/json",
            response.Content.Headers.ContentType?.MediaType, path);
        var result = JsonNode.Parse(text)!.AsObject();
        if (expected >= 400)
        {
            Assert.AreEqual(expected, result["status"]!.GetValue<int>());
            Assert.IsNotNull(result["title"]);
        }
        return result;
    }

    protected static Task<JsonObject> Book(HttpClient client, long classId, int seats = 1, string? key = null) =>
        Send(client, "/enrollments", 201, new { classId, seats }, key ?? Guid.NewGuid().ToString());
}
