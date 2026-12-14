using AutoMapper;
using DataAccessLayer.Entities;
using WebApi.Features.Schedule.Contracts;
using WebApi.Features.Shared.Contracts;

namespace WebApi.Features.Schedule.Queries;

public sealed class ScheduleProfile : Profile
{
    public ScheduleProfile()
    {
        long userId = 0;
        CreateProjection<Class, ScheduleRow>().ConvertUsing(x =>
            new ScheduleRow(x.Id, x.Title, x.StartsAt, x.DurationMinutes,
                new RoomInfo(x.RoomId, x.Room.Name), x.Capacity,
                Math.Max(0, x.Capacity - x.Enrollments.Where(e => e.Status == Enrollment.Active).Sum(e => e.Seats)),
                x.Enrollments.Where(e => e.Status == Enrollment.Active && e.UserId == userId).Sum(e => e.Seats)));
    }
}
