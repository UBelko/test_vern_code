using DataAccessLayer.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace WebApi.Tests.Runtime;

[TestClass, TestCategory("Integration"), TestCategory("Database")]
public sealed class PassConstraintTests : ClubScenario
{
    [TestMethod]
    [DataRow(true, PostgresErrorCodes.UniqueViolation)]
    [DataRow(false, PostgresErrorCodes.CheckViolation)]
    public async Task ExternalWriteCannotDuplicatePassOrMakeBalanceNegative(bool duplicate, string sqlState)
    {
        await using var app = new ApiApplicationFactory();
        using var member = app.CreateClient();
        var user = await Login(member, 2);
        var lesson = await NewClass();
        await using (var db = OpenDatabase())
        {
            var pass = await db.Passes.SingleAsync(x => x.UserId == user);
            if (duplicate)
                db.Passes.Add(new Pass { UserId = user, RemainingVisits = 3, ValidUntil = pass.ValidUntil });
            else
                pass.RemainingVisits = -1;

            var error = await Assert.ThrowsExactlyAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.AreEqual(sqlState, ((PostgresException)error.InnerException!).SqlState);
        }

        await using var check = OpenDatabase();
        Assert.AreEqual(2, (await check.Passes.AsNoTracking().SingleAsync(x => x.UserId == user)).RemainingVisits);
        var receipt = await Book(member, lesson, 2);
        var card = await Send(member, $"/enrollments/{receipt["id"]}");
        Assert.AreEqual(0, card["pass"]!["remainingVisits"]!.GetValue<int>());
    }
}
