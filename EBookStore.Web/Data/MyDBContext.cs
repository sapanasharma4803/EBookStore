using EBookStore.Web.DTOs;
using EBookStore.Web.Models;
using EBookStore.Web.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
using System.Data;

namespace EBookStore.Web.Data
{
    public class MyDBContext : DbContext
    {
        public MyDBContext(DbContextOptions<MyDBContext> options) : base(options) { }

        // Admin User
        public DbSet<AdminUser> adminUser { get; set; }
        public DbSet<AdminUserAddress> adminUserAddress { get; set; }

        public DbSet<Role> Roles { get; set; }
        public DbSet<UserRole> UserRoles { get; set; }

        // Book Related
        public DbSet<Book> Books { get; set; }
        public DbSet<Category> category { get; set; }
        public DbSet<BookTag> BookTags { get; set; }
        public DbSet<BookCategory> BookCategories { get; set; }
        public DbSet<BookPrice> BookPrices { get; set; }
        public DbSet<BookState> BookStates { get; set; }
        public DbSet<BookImage> BookImages { get; set; }
        public DbSet<BookTemplate> BookTemplates { get; set; }
        public DbSet<States> States { get; set; }        
        public DbSet<District> Districts { get; set; }
        public DbSet<CreateFactBook> CreateFactBooks { get; set; }
        public DbSet<CreateFactBookDetails> CreateFactBookDetails { get; set; }
        public DbSet<BookContentMatrix> BookContentMatrices { get; set; }
        public DbSet<PdfRenderBlock> PdfRenderBlocks { get; set; }
        public DbSet<PdfTableColumn> PdfTableColumns { get; set; }
        public DbSet<PdfChartConfig> PdfChartConfigs { get; set; }
        public DbSet<PdfPageLayoutRule> PdfPageLayoutRules { get; set; }
        public DbSet<PdfThemeConfig> PdfThemeConfigs { get; set; }
        public DbSet<BookGenerationJob> BookGenerationJobs { get; set; }
        public DbSet<BookGenerationLog> BookGenerationLogs { get; set; }

        // Customer Related
        public DbSet<Customer> Customers { get; set; }
        public DbSet<CustomerCredential> CustomerCredentials { get; set; }
        public DbSet<CustomerAddress> CustomerAddresses { get; set; }
        public DbSet<CustomerDeliveryAddress> CustomerDeliveryAddresses { get; set; }

        // Order Related
        public DbSet<CartItem> cartitem { get; set; }
        public DbSet<Transaction> Transactions { get; set; }
        public DbSet<OrderItem> OrderItems { get; set; }

        // Website Related
        public DbSet<WebsiteSettings> WebsiteSettings { get; set; }
        public DbSet<WebsiteContent> WebsiteContents { get; set; }
        public DbSet<SocialLink> SocialLinks { get; set; }
        public DbSet<MessageTemplate> MessageTemplates { get; set; }
        public DbSet<Country> Countries { get; set; }

        // Frontend Related
        public DbSet<Menu> Menus { get; set; }
        public DbSet<cms_pages> CmsPages { get; set; }
        public DbSet<cms_video_pages> cms_video_pages { get; set; }
        public DbSet<cms_videos> cms_videos { get; set; }

        public DbSet<BulkOrderDto> bulk_orders { get; set; }
        public DbSet<LibraryLicenseDto> library_licensing { get; set; }
        public DbSet<AcademicPartnerDto> academic_partnership { get; set; }
        public DbSet<ContactEnquiryDto> contact_inquiry { get; set; }
        public DbSet<UserSupportDto> user_support { get; set; }
        public DbSet<RequestQuoteDto> request_quote { get; set; }
        public DbSet<Certification> certifications { get; set; }
        public DbSet<CertificationImage> certification_images { get; set; }
        public DbSet<FaqDto> faqs { get; set; }
        public DbSet<Author> authors { get; set; }
        public DbSet<RecommendationDto> recommendations { get; set; }

        // Cart, Wishlist, Checkout       
        public DbSet<Wishlist> wishlist { get; set; }
        public DbSet<Orders> Orders { get; set; }
        public DbSet<Order_Items> Order_Items { get; set; }

        public DbSet<AdminPasswordHistory> AdminPasswordHistories { get; set; }
        public DbSet<PasswordResetToken> PasswordResetTokens { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Admin
            modelBuilder.Entity<AdminUser>().ToTable("adminuser");
            modelBuilder.Entity<AdminUserAddress>().ToTable("adminuseraddresses");
            modelBuilder.Entity<AdminPasswordHistory>().ToTable("adminpasswordhistory");
            modelBuilder.Entity<Role>().ToTable("role");
            modelBuilder.Entity<UserRole>().ToTable("userrole");

            // Books
            modelBuilder.Entity<Book>().ToTable("book");
            modelBuilder.Entity<Category>()
                        .HasOne(c => c.ParentCategory)
                        .WithMany(c => c.Children)
                        .HasForeignKey(c => c.ParentCategoryId)
                        .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<BookTag>().ToTable("booktag");
            modelBuilder.Entity<BookCategory>().ToTable("bookcategory");
            modelBuilder.Entity<States>().ToTable("states");
            modelBuilder.Entity<District>().ToTable("district");
            modelBuilder.Entity<BookState>().ToTable("bookstate");
            modelBuilder.Entity<BookPrice>().ToTable("bookprice");
            modelBuilder.Entity<BookImage>().ToTable("bookimage");
            modelBuilder.Entity<BookTemplate>().ToTable("booktemplate");

            modelBuilder.Entity<District>(entity =>
            {
                entity.ToTable("district");

                entity.HasKey(d => d.Id);

                entity.Property(d => d.IsActive)
                      .HasColumnType("bit");

                entity.HasOne(d => d.State)
                      .WithMany(s => s.Districts)   // 🔥 IMPORTANT
                      .HasForeignKey(d => d.StateId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<BookTag>()
            .HasIndex(t => t.Name)
            .IsUnique();

            modelBuilder.Entity<BookTag>()
            .ToTable("booktag")
            .HasOne(t => t.Book)
            .WithMany(b => b.Tags)
            .HasForeignKey(t => t.BookId)   // ✅ CORRECT
            .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<CreateFactBook>(entity =>
            {
                entity.ToTable("createfactbook");

                entity.HasKey(e => e.Id);

                entity.Property(e => e.UploadExcelUrl)
                      .HasMaxLength(500);

                entity.Property(e => e.UploadPdfUrl)
                      .HasMaxLength(500);

                // 🔗 State Mapping
                entity.HasOne(e => e.State)
                      .WithMany()
                      .HasForeignKey(e => e.StateId)
                      .OnDelete(DeleteBehavior.Restrict);

                // 🔗 District Mapping (District already linked to State)
                entity.HasOne(e => e.District)
                      .WithMany()
                      .HasForeignKey(e => e.DistrictId)
                      .OnDelete(DeleteBehavior.Restrict);

                // 🔗 BookTemplate Mapping
                entity.HasOne(e => e.TemplateFormat)
                      .WithMany()
                      .HasForeignKey(e => e.TemplateFormatId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<CreateFactBookDetails>(entity =>
            {
                entity.ToTable("createfactbookdetails");

                entity.Property(e => e.UploadExcelData)
                      .HasColumnType("longtext");

                entity.Property(e => e.UploadTextData)
                      .HasColumnType("longtext");

                entity.Property(e => e.UploadImageData)
                      .HasColumnType("longtext");
            });

            // Customers
            modelBuilder.Entity<Customer>().ToTable("customer");
            modelBuilder.Entity<CustomerCredential>().ToTable("customercredential");
            modelBuilder.Entity<CustomerAddress>().ToTable("customeraddress");
            modelBuilder.Entity<CustomerDeliveryAddress>(entity =>
            {
                entity.ToTable("customerdeliveryaddresses");

                entity.HasOne(a => a.Customer)
                      .WithMany(c => c.customerdeliveryaddresses)
                      .HasForeignKey(a => a.CustomerId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // Orders
            modelBuilder.Entity<CartItem>().ToTable("cartitem");
            modelBuilder.Entity<Transaction>().ToTable("transaction");
            modelBuilder.Entity<OrderItem>().ToTable("orderitem");

            // Website
            modelBuilder.Entity<WebsiteSettings>().ToTable("websitesettings");
            modelBuilder.Entity<WebsiteContent>().ToTable("websitecontent");
            modelBuilder.Entity<SocialLink>().ToTable("sociallink");
            modelBuilder.Entity<Country>().ToTable("country");
            modelBuilder.Entity<MessageTemplate>().ToTable("messagetemplate");
            modelBuilder.Entity<Menu>().ToTable("menu");
            modelBuilder.Entity<cms_pages>().ToTable("cms_pages");
            modelBuilder.Entity<cms_video_pages>().ToTable("cms_video_pages");
            modelBuilder.Entity<cms_videos>().ToTable("cms_videos");

            // cms_video_pages
            modelBuilder.Entity<cms_video_pages>()
            .HasMany(p => p.cms_videos)
            .WithOne()  // no navigation property in cms_videos
            .HasForeignKey(v => v.video_page_id)
            .OnDelete(DeleteBehavior.Cascade);

            // cms_videos
            modelBuilder.Entity<cms_videos>(entity =>
            {
                entity.HasKey(e => e.video_id);
            });

            // Bulk/Other DTOs
            modelBuilder.Entity<BulkOrderDto>().ToTable("bulk_orders");
            modelBuilder.Entity<LibraryLicenseDto>().ToTable("library_licensing");
            modelBuilder.Entity<AcademicPartnerDto>().ToTable("academic_partnership");
            modelBuilder.Entity<ContactEnquiryDto>().ToTable("contact_inquiry");
            modelBuilder.Entity<UserSupportDto>().ToTable("user_support");
            modelBuilder.Entity<RequestQuoteDto>().ToTable("request_quote");

            // Certification
            modelBuilder.Entity<Certification>().ToTable("certifications").HasKey(e => e.id);
            modelBuilder.Entity<CertificationImage>().ToTable("certification_images").HasKey(e => e.id);
            modelBuilder.Entity<CertificationImage>()
                        .HasOne(e => e.certification)
                        .WithMany(c => c.certification_images)
                        .HasForeignKey(e => e.certification_id)
                        .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<FaqDto>().ToTable("faqs");
            modelBuilder.Entity<Author>().ToTable("authors");
            modelBuilder.Entity<RecommendationDto>().ToTable("recommendations");

            // Wishlist
            modelBuilder.Entity<Wishlist>()
                        .HasOne(w => w.Book)
                        .WithMany()
                        .HasForeignKey(w => w.book_id);

            // Orders
            modelBuilder.Entity<Orders>()
                        .Property(o => o.status)
                        .HasConversion<string>()
                        .HasMaxLength(20);

            modelBuilder.Entity<Orders>()
                        .HasOne(o => o.Customer)
                        .WithMany()
                        .HasForeignKey(o => o.user_id)
                        .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Orders>()
                        .HasMany(o => o.items)
                        .WithOne(i => i.order)
                        .HasForeignKey(i => i.order_id)
                        .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Order_Items>()
                        .HasOne(i => i.book)
                        .WithMany()
                        .HasForeignKey(i => i.book_id)
                        .HasPrincipalKey(b => b.Id)
                        .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Book>(entity =>
            {
                entity.ToTable("book");

                // Configure foreign key to Author
                entity.HasOne(b => b.Author)
                      .WithMany(a => a.Books)   // Make sure Author has ICollection<Book> Books
                      .HasForeignKey(b => b.AuthorId)
                      .OnDelete(DeleteBehavior.Restrict);
            });

            // Seed default data for WebsiteSettings
            modelBuilder.Entity<WebsiteSettings>().HasData(
                new WebsiteSettings
                {
                    Id = 1,
                    ToEmail = "info@indiastatpublications.com",
                    FromEmail = "info@indiastatpublications.com",
                    GeneralEmail = "info@indiastatpublications.com",
                    Logo = "",
                    Favicon = "",
                    BusinessName = "indiastatpublications",
                    StoreURL = "https://www.indiastatpublications.com/",
                    StoreName = "indiastatpublications",
                    PhoneNumber = "+1234567890",
                    Address = "123 Example St, Example City, EX 12345",
                    RegistrationNumber = "123456789",
                    GoogleAnalyticsCode = ""
                }
            );
        }
    }
}
