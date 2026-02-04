using Microsoft.AspNetCore.Mvc.Rendering;

namespace EBookStore.Web.Models.Enum
{
    public static class CmsPageOptions
    {
        public static List<SelectListItem> Pages => new()
        {
            new("Our Story", "our-story"),
            new("Help Centre", "help-centre"),
            new("User Guides", "user-guides"),
            new("Downloads", "downloads"),
            new("Press & Media", "press-and-media"),
            new("Milestones and Achievement", "milestones-and-achievement"),
            new("Mission & Vision", "mission-vision")
        };
    }

    public static class CmsVideoPageOptions
    {
        public static List<SelectListItem> Pages => new()
        {
            new SelectListItem { Text = "Tutorials", Value = "tutorials" },
            new SelectListItem { Text = "Webinar", Value = "webinar" }
        };
    }
}
