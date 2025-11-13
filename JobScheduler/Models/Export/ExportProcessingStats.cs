namespace JobScheduler.Models.Export
{
    public class ExportProcessingStats
    {
        public int TotalRecords { get; set; }
        public int ProcessedRecords { get; set; }
        public int ExportFailedRecords { get; set; }
        public DateTime StartTime { get; set; } = DateTime.Now;
        public DateTime? EndTime { get; set; }
        public TimeSpan Duration => (EndTime ?? DateTime.Now) - StartTime;

    }
}
