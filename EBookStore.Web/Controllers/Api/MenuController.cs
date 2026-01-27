using EBookStore.Web.Base;
using EBookStore.Web.Data;
using EBookStore.Web.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EBookStore.Web.Controllers.Api
{
    [Route("api/menu")]
    [ApiController]
    public class MenuController : BaseApiController
    {
        private readonly MyDBContext _db;
        private readonly IConfiguration _configuration;

        public MenuController(MyDBContext db, IConfiguration configuration)
        {
            _db = db;
            _configuration = configuration;
        }

        List<Menu> BuildMenuTree(List<Menu> menus, int parentId)
        {
            return menus
                .Where(m => m.ParentId == parentId)
                .OrderBy(m => m.MenuPriority)
                .Select(m => new Menu
                {
                    Id = m.Id,
                    MenuName = m.MenuName,
                    MenuUrl = m.MenuUrl,
                    ParentId = m.ParentId,
                    MenuPriority = m.MenuPriority,
                    MenuType = m.MenuType,
                    Children = BuildMenuTree(menus, m.Id)
                })
                .ToList();
        }

        [HttpGet("menulist")]
        public async Task<IActionResult> GetMenuList()
        {
            // 1. Get base menus
            var menus = await _db.Menus
                .OrderBy(m => m.MenuPriority)
                .Select(m => new Menu
                {
                    Id = m.Id,
                    MenuName = m.MenuName,
                    MenuUrl = m.MenuUrl,
                    ParentId = m.ParentId,
                    MenuPriority = m.MenuPriority
                })
                .ToListAsync();

            // 2. Inject Categories under ParentId = 13
            var formatcategories = (await _db.category
                              .Where(c => c.ParentCategoryId==null && c.CategoryType== "By Format")
                              .OrderBy(c => c.Id)
                              .ToListAsync())
                              .Select((c, index) => new Menu
                              {
                                  Id = 1000 + c.Id,
                                  MenuName = c.Name,
                                  MenuUrl = "/categories/"+c.Slug,
                                  MenuType="format",
                                  ParentId = 13
                              })
                              .ToList();

            var genrecategories = (await _db.category
                              .Where(c => c.ParentCategoryId == null && c.CategoryType == "By Genre")
                              .OrderBy(c => c.Id)
                              .ToListAsync())
                              .Select((c, index) => new Menu
                              {
                                  Id = 1000 + c.Id,
                                  MenuName = c.Name,
                                  MenuUrl = "/categories/" + c.Slug,
                                  MenuType = "genre",
                                  ParentId = 14
                              })
                              .ToList();

            // 3. Inject States under ParentId = 15
            var states = await _db.States
                .OrderBy(s => s.Id)
                .Select(s => new Menu
                {
                    Id = 2000 + s.Id,
                    MenuName = s.Name,
                    MenuUrl = "/state/" + s.Name.Replace(" ", "-").ToLower(),
                    MenuType = "state",
                    ParentId = 15
                })
                .ToListAsync();

            menus.AddRange(formatcategories);
            menus.AddRange(genrecategories);
            menus.AddRange(states);

            // 4. Build hierarchy
            var menuTree = BuildMenuTree(menus, 0);

            return Success(menuTree, "Successful");
        }
    }
}
