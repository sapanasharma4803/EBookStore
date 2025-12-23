using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class WebsiteSettings
    {

        public int Id { get; internal set; }               // ID for primary settings

        [MaxLength(100)]
        public string? ToEmail { get; set; }               // Email address for receiving notifications

        [MaxLength(100)]
        public string? FromEmail { get; set; }             // Email address used to send notifications

        [MaxLength(100)]
        public string? GeneralEmail { get; set; }          // General email address for inquiries

        [MaxLength(100)]
        public string? Logo { get; set; }                  // Path or URL to the website's logo

        [MaxLength(100)]
        public string? Favicon { get; set; }               // Path or URL to the website's favicon

        [MaxLength(255)]
        public string? BusinessName { get; set; }          // Name of the business

        [MaxLength(255)]
        public string? StoreURL { get; set; }              // URL of the store/website

        [MaxLength(255)]
        public string? StoreName { get; set; }             // Name of the store

        [MaxLength(15)]
        public string? PhoneNumber { get; set; }           // Contact phone number

        [MaxLength(255)]
        public string? Address { get; set; }               // Business address

        [MaxLength(255)]
        public string? RegistrationNumber { get; set; }    // Registration number of the business

        [MaxLength(255)]
        public string? GoogleAnalyticsCode { get; set; }   // Google Analytics tracking code
    }
}
