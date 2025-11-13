namespace JobScheduler.Models.Configuration
{
    public class ImportTarget
    {
        public string? DatabaseKey { get; set; } //DB import için
        public string? TableName { get; set; } //DB import için
        public string? TargetPath { get; set; } //FILE import için hedef dizin
    }
}
