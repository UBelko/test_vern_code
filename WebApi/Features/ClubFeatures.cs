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
    public static void AddClubFeatures(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAutoMapper(options =>
        {
            options.LicenseKey = configuration["AutoMapper:LicenseKey"];
        }, typeof(ScheduleProfile).Assembly);
        services.AddSingleton<IValidator<SeatInput>, SeatInputValidator>();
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
