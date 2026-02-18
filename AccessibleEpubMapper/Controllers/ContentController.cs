using AccessibleEpubMapper.Models;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace AccessibleEpubMapper.Controllers
{
    public class ContentController : Controller
    {
        private readonly string jsonPath =
        Path.Combine(Directory.GetCurrentDirectory(), "wwwroot/paratag/paratag.json");

        public IActionResult Panel()
        {
            var json = System.IO.File.ReadAllText(jsonPath);
            var model = JsonSerializer.Deserialize<ContentModel>(json);
            return PartialView("_ContentPanel", model);
        }

        [HttpPost]
        public IActionResult Add(string value)
        {
            var model = ReadJson();
            model.Items.Add(value);
            WriteJson(model);
            return Ok();
        }

        // Remove item
        [HttpPost]
        public IActionResult Remove(string value)
        {
            var model = ReadJson();
            model.Items.Remove(value);
            WriteJson(model);
            return Ok();
        }

        private ContentModel ReadJson()
        {
            var json = System.IO.File.ReadAllText(jsonPath);
            return JsonSerializer.Deserialize<ContentModel>(json)!;
        }

        public IActionResult TagSelect()
        {
            var model = ReadJson();
            return PartialView("_TagSelect", model);
        }
        private void WriteJson(ContentModel model)
        {
            var json = JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true });
            System.IO.File.WriteAllText(jsonPath, json);
        }
        public IActionResult Index()
        {
            return View();
        }
    }
}
