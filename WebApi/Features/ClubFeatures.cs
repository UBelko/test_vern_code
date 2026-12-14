using DataAccessLayer.Bookings;
using FluentValidation;
using WebApi.Auth;
using WebApi.Features.Analytics;
using WebApi.Features.Enrollments;
using WebApi.Features.Enrollments.Commands;
using WebApi.Features.Enrollments.Queries;
using WebApi.Features.Schedule;
using WebApi.Features.Waitlist;

namespace WebApi.Features;

internal static class ClubFeatures
{
    public static void AddClubFeatures(this IServiceCollection services)
    {
        // решение: AutoMapper 14 используем только для проекции расписания, без рекурсивного маппинга объектов.
        services.AddSingleton<AutoMapper.IConfigurationProvider>(
            new AutoMapper.MapperConfiguration(cfg => cfg.AddProfile<ScheduleProfile>()));
        services.AddSingleton<IValidator<SeatInput>, SeatInputValidator>();
        services.AddSingleton<IValidator<LoadRequest>, LoadRequestValidator>();
        services.AddSingleton<IValidator<ScheduleRequest>, ScheduleRequestValidator>();
        services.AddScoped<Login>();
        services.AddScoped<BookingTransactions>();
        services.AddScoped<CreateBooking>();
        services.AddScoped<ResizeBooking>();
        services.AddScoped<CancelBooking>();
        services.AddScoped<GetBooking>();
        services.AddScoped<JoinWaitlist>();
        services.AddScoped<LeaveWaitlist>();
        services.AddScoped<GetSchedule>();
        services.AddScoped<GetLoad>();
    }
}
