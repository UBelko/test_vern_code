using Common.Database.Interfaces;

namespace DataAccessLayer.Entities;

public sealed class WaitlistEntry : IEntity
{
    public long Id { get; set; }
    public long ClassId { get; set; }
    public long UserId { get; set; }
    public int Seats { get; set; }
    public string Status { get; set; } = "waiting";
    public DateTime CreatedAt { get; set; }
    public string RequestHash { get; set; } = null!;
    public int InitialPosition { get; set; }
}
