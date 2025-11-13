using JobScheduler.HostedServices;
using JobScheduler.Interfaces;
using JobScheduler.Jobs;
using JobScheduler.Models.Configuration;
using JobScheduler.Services;
using JobScheduler.Services.Import;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Quartz;
using Quartz.Impl;

namespace JobScheduler.Configuration
{
    public static class ServiceConfiguration
    {
        public static IServiceCollection AddJobSchedulerServices(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            // JobConfigurations'ı Options pattern ile kaydet
            var jobConfigSection = configuration.GetSection("JobConfigurations");
            services.Configure<JobConfigurations>(jobConfigSection);

            // Database Service
            services.AddScoped<IDatabaseService, DatabaseService>();

            // Export Format Services
            services.AddScoped<IExportFormatService, JsonExportService>();
            services.AddScoped<IExportFormatService, CsvExportService>();
            services.AddScoped<IExportFormatService, FileExportService>();

            // Import Format Services
            services.AddScoped<IImportFormatService, JsonImportService>();
            services.AddScoped<IImportFormatService, CsvImportService>();
            services.AddScoped<IImportFormatService, FileImportService>();

            // Jobs
            services.AddTransient<GenericExportJob>();
            services.AddTransient<GenericImportJob>();

            // Quartz Scheduler
            services.AddSingleton<ISchedulerFactory, StdSchedulerFactory>();
            services.AddSingleton<JobSchedulerService>();

            // Hosted Services
            services.AddHostedService<JobSchedulerHostedService>();
            services.AddHostedService<ImportFileWatcherService>();

            return services;
        }
    }
}
