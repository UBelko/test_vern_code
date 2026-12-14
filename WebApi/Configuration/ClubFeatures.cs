using DataAccessLayer.Bookings;
using FluentValidation;
using WebApi.Features.Analytics.Contracts;
using WebApi.Features.Analytics.Queries;
using WebApi.Features.Analytics.Validation;
using WebApi.Features.Auth.Commands;
using WebApi.Features.Enrollments.Commands;
using WebApi.Features.Enrollments.Queries;
using WebApi.Features.Schedule.Contracts;
using WebApi.Features.Schedule.Queries;
using WebApi.Features.Schedule.Validation;
using WebApi.Features.Shared.Contracts;
using WebApi.Features.Shared.Validation;
using WebApi.Features.Waitlist.Commands;

namespace WebApi.Configuration;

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
        services.AddScoped<LoginCommand>();
        services.AddScoped<BookingTransactions>();
        services.AddScoped<CreateBookingCommand>();
        services.AddScoped<ResizeBookingCommand>();
        services.AddScoped<CancelBookingCommand>();
        services.AddScoped<GetBookingQuery>();
        services.AddScoped<JoinWaitlistCommand>();
        services.AddScoped<LeaveWaitlistCommand>();
        services.AddScoped<GetScheduleQuery>();
        services.AddScoped<GetLoadQuery>();
    }
}
