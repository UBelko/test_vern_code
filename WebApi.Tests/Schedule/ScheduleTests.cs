using AutoMapper.Internal;
using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WebApi.Features.Schedule.Contracts;

namespace WebApi.Tests.Schedule;

[TestClass, TestCategory("Integration"), TestCategory("Schedule")]
public sealed class ScheduleTests : ClubScenario
{
    [TestMethod]
    public async Task AutoMapperOnlyProjectsTheScheduleAndDoesNotRegisterAnObjectMapper()
    {
        await using var app = new ApiApplicationFactory();
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        Assert.IsNull(services.GetService<AutoMapper.IMapper>());
        var config = services.GetRequiredService<AutoMapper.IConfigurationProvider>();
        config.AssertConfigurationIsValid();
        var map = config.Internal().GetAllTypeMaps().Single();
        Assert.IsTrue(map.Projection);
        Assert.AreEqual(typeof(Class), map.SourceType);
        Assert.AreEqual(typeof(ScheduleRow), map.DestinationType);
    }

    [TestMethod]
    public async Task SameStartAndPartialMicrosecondBoundsKeepEveryLessonOnce()
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        await Login(member);
        var at = DateTime.UtcNow.Date.AddDays(80).AddHours(7);
        var firstId = await NewClass(5, at);
        await using var db = OpenDatabase();
        var secondId = await NewClass(5, at);
        await NewClass(5, at, true);
        await Book(member, firstId, 2);
        await Book(member, firstId);
        var from = at.AddHours(3).ToString("yyyy-MM-ddTHH:mm:ss") + "%2B03:00";
        var path = $"/schedule?from={from}&to={at.AddTicks(1):O}&limit=1";
        var first = await Send(member, path);
        var item = first["items"]![0]!;
        Assert.AreEqual(firstId, item["classId"]!.GetValue<long>());
        Assert.AreEqual(2, item["freeSeats"]!.GetValue<int>());
        Assert.AreEqual(3, item["mySeats"]!.GetValue<int>());
        var token = first["continuationToken"]!.ToString();
        var last = await Send(member, path + "&continuationToken=" + token);
        Assert.AreEqual(secondId, last["items"]![0]!["classId"]!.GetValue<long>());
        Assert.IsTrue(last.ContainsKey("continuationToken"));
        Assert.IsNull(last["continuationToken"]);
        var shifted = path.Replace(at.AddTicks(1).ToString("O"), at.AddTicks(2).ToString("O"));
        await Send(member, shifted + "&continuationToken=" + token, 400);
        var bad = (token[0] == 'A' ? "B" : "A") + token[1..];
        await Send(member, path + "&continuationToken=" + bad, 400);
        var room = await db.Classes.Where(x => x.Id == firstId).Select(x => x.RoomId).SingleAsync();
        await Send(member, path + $"&roomId={room}&continuationToken={token}", 400);
        var empty = await Send(member, $"/schedule?from={at.AddTicks(1):O}&to={at.AddSeconds(1):O}");
        Assert.AreEqual(0, empty["items"]!.AsArray().Count);
    }

    [TestMethod, TestCategory("Contract")]
    [DataRow("limit=0")]
    [DataRow("limit=101")]
    [DataRow("limit=")]
    [DataRow("roomId=")]
    [DataRow("continuationToken=")]
    public async Task InvalidQueriesReturnProblemDetails(string suffix)
    {
        await using var app = new ApiApplicationFactory();
        using var client = app.CreateClient();
        await Login(client);
        await Send(client, "/schedule?from=2026-03-01T10:00&to=2026-03-02T10:00&" + suffix, 400);
    }
}
