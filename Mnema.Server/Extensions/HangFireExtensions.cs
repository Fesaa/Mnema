using System;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Mnema.API.Scheduling;
using Mnema.Models.Internal;
using Mnema.Server.Helpers;
using Mnema.Server.Metrics;

namespace Mnema.Server.Extensions;

public static class HangFireExtensions
{
    extension(IServiceCollection services)
    {
        public void AddAndConfigureHangFire(IConfiguration configuration)
        {
            var psql = configuration.GetConnectionString(ConfigurationKeys.PostgresConnectionKey);

            services.AddHangfire((sp, config) =>
            {
                config.UseFilter(new ExceptionJobFilter());
                config.UseFilter(new MetricsJobFilter(sp.GetRequiredService<JobMetrics>()));

                if (!string.IsNullOrEmpty(psql))
                {
                    config.UsePostgreSqlStorage(
                            options => { options.UseNpgsqlConnection(psql); },
                            new PostgreSqlStorageOptions
                            {
                                SchemaName = "HangFire",
                                PrepareSchemaIfNecessary = true,
                                QueuePollInterval = TimeSpan.FromSeconds(15),
                                UseSlidingInvisibilityTimeout = true,
                            })
                        .UseSerilogLogProvider();
                    return;
                }

                config.UseInMemoryStorage()
                    .UseSerilogLogProvider();
            });
            services.AddHangfireServer(options =>
            {
                options.Queues = [HangfireQueue.Default];
            });

            foreach (var queue in HangfireQueue.SequentialQueues)
            {
                services.AddHangfireServer(options =>
                {
                    options.Queues = [queue];
                    options.WorkerCount = 1;
                });
            }
        }
    }
}
