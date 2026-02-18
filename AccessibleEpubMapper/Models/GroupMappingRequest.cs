namespace AccessibleEpubMapper.Models
{
    public class GroupMappingRequest
    {
        public string JobId { get; set; }
        public List<string> Files { get; set; }
        public List<TagMapping> Mappings { get; set; }
    }
}
