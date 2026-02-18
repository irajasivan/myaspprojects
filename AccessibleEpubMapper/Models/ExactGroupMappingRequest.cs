namespace AccessibleEpubMapper.Models
{
    public class ExactGroupMappingRequest
    {
        public string JobId { get; set; }
        public List<string> Files { get; set; }
        public string File { get; set; }
        public List<ExactTagMapping> Mappings { get; set; }
    }
}
