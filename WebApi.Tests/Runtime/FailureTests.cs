using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WebApi.Features.Enrollments.Commands;
using WebApi.Features.Shared;
using WebApi.Middleware;

namespace WebApi.Tests.Runtime;

[TestClass, TestCategory("Integration"), TestCategory("Logging")]
public sealed class FailureTests : ClubScenario
{
    private sealed class Capture : ILogger<ExceptionHandlingMiddleware>
    {
        public List<(LogLevel Level, int Id, string Text)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? error,
            Func<TState, Exception?, string> formatter) => Entries.Add((level, eventId.Id, formatter(state, error) + error));
    }

    [TestMethod]
    public async Task ClientAbortDoesNotProduceAProblemOrServerError()
    {
        await using var app = new ApiApplicationFactory();
        using var scope = app.Services.CreateScope();
        var context = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            RequestAborted = new CancellationToken(true)
        };
        context.Response.Body = new MemoryStream();
        var capture = new Capture();
        var middleware = new ExceptionHandlingMiddleware(request => Task.FromCanceled(request.RequestAborted), capture);
        await middleware.InvokeAsync(context, scope.ServiceProvider.GetRequiredService<IProblemDetailsService>(),
            scope.ServiceProvider.GetRequiredService<RequestClock>());
        Assert.AreEqual(0L, context.Response.Body.Length);
        Assert.AreEqual(1002, capture.Entries.Single().Id);
        Assert.AreEqual(LogLevel.Information, capture.Entries.Single().Level);
    }

    [TestMethod, TestCategory("Rollback")]
    public async Task UnexpectedFailureHasOneSafeErrorAndDoesNotChargeTheMember()
    {
        const string secret = "sensitive-diagnostic-value";
        var capture = new Capture();
        await using var factory = new ApiApplicationFactory();
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
        {
            services.AddSingleton<ILogger<ExceptionHandlingMiddleware>>(capture);
            services.AddScoped<CreateBookingCommand>(_ => throw new InvalidOperationException(secret));
        }));
        using var member = app.CreateClient();
        var owner = await Login(member, 3);
        var classId = await NewClass();
        member.DefaultRequestHeaders.Add("Idempotency-Key", "failure");
        using var reply = await member.PostAsJsonAsync("/enrollments", new { classId, seats = 1 });
        Assert.AreEqual(HttpStatusCode.InternalServerError, reply.StatusCode);
        var problem = await reply.Content.ReadFromJsonAsync<JsonObject>();
        Assert.AreEqual(500, problem!["status"]!.GetValue<int>());
        Assert.AreEqual("Internal server error", problem["title"]!.GetValue<string>());
        Assert.IsFalse(problem.ToString().Contains(secret));
        await using var check = OpenDatabase();
        Assert.AreEqual(3, (await check.Passes.SingleAsync(x => x.UserId == owner)).RemainingVisits);
        Assert.IsFalse(await check.Enrollments.AnyAsync(x => x.ClassId == classId));
        var entry = capture.Entries.Single(x => x.Level == LogLevel.Error);
        Assert.AreEqual(1001, entry.Id);
        StringAssert.Contains(entry.Text, nameof(InvalidOperationException));
        Assert.IsFalse(entry.Text.Contains(secret));
    }
}
