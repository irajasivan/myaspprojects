namespace AccessibleEpubMapper.Models
{
    public class ApplyTagMappingRequest
    {
        public string JobId { get; set; }
        public string File { get; set; }
        public string Xhtml { get; set; }
        public List<TagMap> Mappings { get; set; }
    }
}
