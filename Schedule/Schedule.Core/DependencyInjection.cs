using Schedule.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Schedule.Core
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplicationCore(this IServiceCollection services)
        {
            services.AddScoped<EmployeeService>();
            services.AddScoped<ScheduleService>();
            services.AddScoped<MeetingService>();
            services.AddScoped<ReportService>();
            services.AddScoped<GroupService>();
            services.AddScoped<LocationService>();
            services.AddScoped<TeamService>();
            services.AddScoped<AnnouncementService>();
            services.AddScoped<SpiritualThoughtService>();
            services.AddScoped<NotificationService>();
            services.AddScoped<DocService>();
            services.AddScoped<DayReportService>();
            services.AddScoped<TaskService>();
            services.AddScoped<HolidayService>();

            return services;
        }
    }
}
