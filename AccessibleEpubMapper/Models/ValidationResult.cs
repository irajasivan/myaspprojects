namespace AccessibleEpubMapper.Models
{
    public class ValidationResult
    {
        public string Level { get; set; } // Error / Warning / Info
        public string Message { get; set; }
        public string File { get; set; }
    }
}
