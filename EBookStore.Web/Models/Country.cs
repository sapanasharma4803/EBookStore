using System.ComponentModel.DataAnnotations;

namespace EBookStore.Web.Models
{
    public class Country
    {
        public int CountryId { get; set; }

        [MaxLength(100)]
        public string CountryName { get; set; }

        [MaxLength(10)]
        public string CountryCodeAlpha2 { get; set; }

        [MaxLength(10)]
        public string CountryCodeAlpha3 { get; set; }

        [MaxLength(10)]
        public string PhoneCountryCode { get; set; }

        public bool Status { get; set; } = true;
    }
}
