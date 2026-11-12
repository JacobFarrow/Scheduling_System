using Byui.Schedule.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Byui.Schedule.Core
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplicationCore(this IServiceCollection services)
        {
            services.AddScoped<EmployeeService>();
            services.AddScoped<ScheduleService>();
            services.AddScoped<MeetingService>();
            services.AddScoped<ReportService>();

            return services;
        }
    }
}
