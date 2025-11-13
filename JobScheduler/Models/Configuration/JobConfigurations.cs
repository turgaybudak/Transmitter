using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace JobScheduler.Models.Configuration
{
    public class JobConfigurations
    {
        public List<ExportJobConfiguration> ExportJobs { get; set; } = new();
        public List<ImportJobConfiguration> ImportJobs { get; set; } = new();
    }
}
