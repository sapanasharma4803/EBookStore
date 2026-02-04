namespace EBookStore.Web.Models
{
    public class MessageTemplate
    {
        public int MessageTemplateId { get; set; }

        public string TemplateName { get; set; }

        public string Type { get; set; } // 1 SMS // 2 EMAIL
        public string Subject { get; set; }
        public string Body { get; set; }
        public bool Status { get; set; } = true;
    }
}
