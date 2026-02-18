using AccessibleEpubMapper.Models;
using Microsoft.AspNetCore.Mvc;
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using System.Linq;
using System.Reflection.Emit;
using System.Text.RegularExpressions;

namespace AccessibleEpubMapper.Controllers
{
    public class EpubController : Controller
    {
        //private readonly string epubPath = Path.Combine("D:/myprojects", "9781837653966.epub");
        public string xhtmlFolder = string.Empty;
        public string cssFolder = string.Empty;
        public string currentJobID = string.Empty;
        public string opfDocument = string.Empty;
        private readonly IWebHostEnvironment _env;
        private static readonly XNamespace xhtml = "http://www.w3.org/1999/xhtml";
        private static readonly XNamespace epub = "http://www.idpf.org/2007/ops";
        public EpubController(IWebHostEnvironment env)
        {
            _env = env;
        }
        public IActionResult Index()
        {
            return View();
        }

        //[HttpPost]
        //public IActionResult LoadFromPath(string epubPath)
        //{
        //    if (string.IsNullOrWhiteSpace(epubPath))
        //        return BadRequest("EPUB path is required");

        //    // IMPORTANT: validate extension
        //    if (!epubPath.EndsWith(".epub", StringComparison.OrdinalIgnoreCase))
        //        return BadRequest("Invalid EPUB file");

        //    // IMPORTANT: validate file exists
        //    if (!System.IO.File.Exists(epubPath))
        //        return BadRequest("File not found");

        //    // Create working directory
        //    var jobId = Guid.NewGuid().ToString();
        //    var workBase = Path.Combine(
        //        Directory.GetCurrentDirectory(),
        //        "epub-work",
        //        jobId
        //    );

        //    Directory.CreateDirectory(workBase);

        //    var extractPath = Path.Combine(workBase, "extracted");

        //    // Copy EPUB into working folder
        //    var localEpub = Path.Combine(workBase, "original.epub");
        //    System.IO.File.Copy(epubPath, localEpub, true);

        //    // Extract
        //    ZipFile.ExtractToDirectory(localEpub, extractPath);

        //    return Json(new
        //    {
        //        jobId,
        //        extractPath
        //    });
        //}

        [HttpPost]
        public async Task<IActionResult> Upload([FromForm] IFormFile epubFile)
        {
            if (epubFile == null || !epubFile.FileName.EndsWith(".epub"))
                return BadRequest("Invalid EPUB file");

            // Create working directory
            var jobId = Guid.NewGuid().ToString();
            HttpContext.Session.SetString("currentJobID", jobId);

            var workBase = Path.Combine(
                Directory.GetCurrentDirectory(),
                "epub-work",
                jobId
            );
            Directory.CreateDirectory(workBase);

            var epubPath = Path.Combine(workBase, epubFile.FileName);

            using (var fs = new FileStream(epubPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 64 * 1024, useAsync: true))
            {
                await epubFile.CopyToAsync(fs);
            }

            var zipPath = epubPath.ToString().Replace(".epub", ".zip");
            System.IO.File.Move(epubPath, zipPath);

            var extractPath = Path.Combine(workBase, "extracted");

            Directory.CreateDirectory(extractPath);

            // Extract
            ZipFile.ExtractToDirectory(zipPath, extractPath, true);

            var containerPath = Path.Combine(extractPath, "META-INF", "container.xml");
            var xml = XDocument.Load(containerPath);
            XNamespace ns = "urn:oasis:names:tc:opendocument:xmlns:container";
            var opfRelativePath = xml
            .Descendants(ns + "rootfile")
            .First()
            .Attribute("full-path")
            .Value;

            var opfFullPath = Path.Combine(extractPath, opfRelativePath);
            HttpContext.Session.SetString("opfDocument", opfFullPath.ToString());
            var opfDoc = XDocument.Load(opfFullPath);
            XNamespace opfNs = "http://www.idpf.org/2007/opf";

            var cssHrefs = opfDoc
            .Descendants(opfNs + "item")
            .Where(i => i.Attribute("media-type")?.Value == "text/css")
            .Select(i => i.Attribute("href")?.Value)
            .Where(h => !string.IsNullOrEmpty(h))
            .ToList();

            //take the html folder
            xhtmlFolder = Path.GetDirectoryName(opfRelativePath);
            HttpContext.Session.SetString("XhtmlFolder", xhtmlFolder);

            cssFolder = Path.Combine(extractPath, xhtmlFolder, cssHrefs[0]);

            //change a value in css
            string cssContent = System.IO.File.ReadAllText(cssFolder);
            cssContent = Regex.Replace(
                    cssContent,
                    @"a\s*\{\s*text-decoration\s*:\s*none\s*;\s*\}",
                    @"a {
                  color: #0033cc;
                  text-decoration: underline;
                  text-decoration-thickness: 1px;
                }", RegexOptions.IgnoreCase
                );
            System.IO.File.WriteAllText(cssFolder, cssContent);

            var htmlToXhtmlMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var htmlFiles = Directory.GetFiles(
                extractPath,
                "*.html",
                SearchOption.AllDirectories
            );

            foreach (var file in htmlFiles)
            {
                string oldName = Path.GetFileName(file);
                string newName = Path.ChangeExtension(oldName, ".xhtml");

                htmlToXhtmlMap[oldName] = newName;

                string newFilePath = Path.ChangeExtension(file, ".xhtml");
                if (!System.IO.File.Exists(newFilePath))
                {
                    System.IO.File.Move(file, newFilePath);
                }
            }

            var xhtmlFiles = Directory.GetFiles(
                extractPath,
                "*.xhtml",
                SearchOption.AllDirectories
            );
            foreach (var file in xhtmlFiles)
            {
                string content = System.IO.File.ReadAllText(file);
                foreach (var kvp in htmlToXhtmlMap)
                {
                    content = content.Replace(kvp.Key, kvp.Value);
                }
                System.IO.File.WriteAllText(file, content);
            }

            //change html to xhtml in opf file.
            string opfcontent = System.IO.File.ReadAllText(opfFullPath);
            foreach (var kvp in htmlToXhtmlMap)
            {
                opfcontent = opfcontent.Replace(kvp.Key, kvp.Value);
            }
            System.IO.File.WriteAllText(opfFullPath, opfcontent);

            //change html to xhtml in ncx
            var ncxFile = Directory
             .EnumerateFiles(extractPath, "*.ncx", SearchOption.AllDirectories)
             .FirstOrDefault();
            string ncxcontent = System.IO.File.ReadAllText(ncxFile);
            foreach (var kvp in htmlToXhtmlMap)
            {
                ncxcontent = ncxcontent.Replace(kvp.Key, kvp.Value);
            }
            System.IO.File.WriteAllText(ncxFile, ncxcontent);

            ////add styles for showing all the tag in preview.
            //var cssContent = System.IO.File.ReadAllText(cssFolder, Encoding.UTF8);

            //cssContent = cssContent + "\r" + "\r*[data-preview-tag] {\routline: 1px dashed rgba(0, 123, 255, 0.4);\rposition: relative;\r}\r\r*[data-preview-tag]::before {\rcontent: \"[\" attr(data-preview-tag) \"]\";\rposition: absolute;\rtop: -1.2em;\rleft: 0;\rfont-size: 10px;\rfont-family: monospace;\rcolor: #fff;\rbackground: #007bff;\rpadding: 1px 4px;\rborder-radius: 3px;\rpointer-events: none;\rwhite-space: nowrap;\rz-index: 9999;\r}\r";

            //System.IO.File.WriteAllText(cssFolder, cssContent);

            //take the html folder
            cssFolder = Path.GetDirectoryName(cssFolder);
            HttpContext.Session.SetString("CSSFolder", cssFolder);

            return Json(new
            {
                jobId,
                extractPath
            });
        }

        [HttpPost]
        public async Task<IActionResult> PDFUpload([FromForm] IFormFile pdfFile)
        {
            var pdfJobId = HttpContext.Session.GetString("currentJobID");

            if (pdfFile == null || !pdfFile.FileName.EndsWith(".pdf"))
                return BadRequest("Invalid PDF file");
            var jobIdPath = Path.Combine(
                    _env.ContentRootPath,
                    "wwwroot",
                    "epub-work",
                    pdfJobId
                );

            Directory.CreateDirectory(jobIdPath);

            var pdfPath = Path.Combine(
                    _env.ContentRootPath,
                    "wwwroot",
                    "epub-work",
                    pdfJobId,
                    "pdf"
                );

            Directory.CreateDirectory(pdfPath);

            var pdfFilePath = Path.Combine(pdfPath, pdfFile.FileName);
            var pdfFileName = pdfFile.FileName;
            using (var fs = new FileStream(pdfFilePath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 64 * 1024, useAsync: true))
            {
                await pdfFile.CopyToAsync(fs);
            }
            pdfPath = Path.Combine(
                "epub-work",
                pdfJobId,
                "pdf",
                pdfFileName
            );
            pdfPath = pdfPath.Replace("\\", "/");
            return Json(new
            {
                pdfPath

            });
        }

        [HttpGet("PreviewPdf")]
        public IActionResult PreviewPdf(string jobId, string fileName)
        {
            var pdfPath = Path.Combine(
                _env.ContentRootPath,
                "epub-work",
                jobId,
                "pdf",
                fileName
            );

            if (!System.IO.File.Exists(pdfPath))
                return NotFound();

            pdfPath = Path.Combine(
                "~\\\\",
                "epub-work",
                jobId,
                "pdf",
                fileName
            );

            return Json(new
            {
                pdfPath
            });
        }

        [HttpGet]
        [DisableRequestSizeLimit]
        public IActionResult GetXhtmlFiles(string jobId)
        {
            var xhtmlFolder = HttpContext.Session.GetString("XhtmlFolder");
            var basePath = Path.Combine(
                    _env.ContentRootPath,
                    "epub-work",
                    jobId,
                    "extracted",
                    xhtmlFolder,
                    "xhtml"
                );

            var files = Directory.GetFiles(basePath, "*.xhtml", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(basePath, f));

            return Json(files);
        }

        [HttpGet]
        public IActionResult LoadpdfFiles(string jobId)
        {
            var xhtmlFolder = HttpContext.Session.GetString("XhtmlFolder");
            var basePath = Path.Combine("epub-work", jobId, "extracted/" + xhtmlFolder  + "/xhtml");
            var xhtmlFiles = Directory
                .GetFiles(basePath, "*.xhtml", SearchOption.AllDirectories)
                .Select(f => new {
                    FileName = Path.GetFileName(f),
                    FullPath = f
                });

            return Json(xhtmlFiles);
        }
        public IActionResult LoadXhtml(string jobId, string file)
        {
            var xhtmlFolder = HttpContext.Session.GetString("XhtmlFolder");
            var fullPath = Path.Combine(
                    _env.ContentRootPath,
                    "epub-work",
                    jobId,
                    "extracted",
                    xhtmlFolder,
                    "xhtml",
                    file
                );
            //var fullPath = Path.Combine("epub-work", jobId, "extracted", file);
            var content = System.IO.File.ReadAllText(fullPath);
            return Content(content, "application/xhtml+xml");
        }
        public IActionResult SaveXhtml(string jobId, string file, [FromBody] string content)
        {
            var xhtmlFolder = HttpContext.Session.GetString("XhtmlFolder");
            var fullPath = Path.Combine(
                    _env.ContentRootPath,
                    "epub-work",
                    jobId,
                    "extracted",
                    xhtmlFolder,
                    "xhtml",
                    file
                );
            //var fullPath = Path.Combine("epub-work", jobId, "extracted", file);
            System.IO.File.WriteAllText(fullPath, content);
            return Ok();
        }

        XElement ParseTag(string tag)
        {
            // Ensure it's a valid standalone element
            if (!tag.EndsWith(">"))
                tag += ">";

            if (!tag.Contains("</"))
                tag = tag.Replace(">", " />");

            return XElement.Parse(tag);
        }

        bool ClassMatches(XElement el, string sourceClass)
        {
            if (string.IsNullOrWhiteSpace(sourceClass))
                return true; // no class filter → match all

            var classAttr = el.Attribute("class");
            if (classAttr == null)
                return false;

            var classes = classAttr.Value
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);

            return classes.Contains(sourceClass);
        }
        bool AttributesExactlyMatch(XElement a, XElement b)
        {
            var aAttrs = a.Attributes()
                          .OrderBy(x => x.Name.LocalName)
                          .Select(x => (x.Name.LocalName, x.Value))
                          .ToList();

            var bAttrs = b.Attributes()
                          .OrderBy(x => x.Name.LocalName)
                          .Select(x => (x.Name.LocalName, x.Value))
                          .ToList();

            return aAttrs.SequenceEqual(bAttrs);
        }

        [HttpPost]
        public IActionResult ApplyTagMapping([FromBody] ApplyTagMappingRequest req)
        {
            var xhtmlFolder = HttpContext.Session.GetString("XhtmlFolder");
            var path = Path.Combine(
                _env.ContentRootPath,
                "epub-work",
                req.JobId,
                "extracted",
                xhtmlFolder,
                "xhtml",
                req.File
            );

            var xhtmlText = System.IO.File.ReadAllText(path, Encoding.UTF8);

            var doc = XDocument.Parse(
                xhtmlText,
                LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo
            );

            //var doc = XDocument.Parse(req.Xhtml, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
            //foreach (var map in req.Mappings)
            //{
            //    var elements = doc.Descendants()
            //        .Where(e => e.Name.LocalName == map.Source)
            //        .ToList();

            //    foreach (var el in elements)
            //    {
            //        el.Name = el.Name.Namespace + map.Target;
            //    }
            //}
            foreach (var map in req.Mappings)
            {
                var sourceDef = map.Source;
                var sourceClass = map.SourceClass;
                var targetDef = map.Target;

                var matches = doc.Descendants()
                    .Where(e =>
                        e.Name.LocalName == sourceDef &&
                        ClassMatches(e, sourceClass))
                    .ToList();

                foreach (var el in matches)
                {
                    if (el.Name.LocalName != targetDef)
                    {
                        el.Name = el.Name.Namespace + targetDef;
                    }

                    // ✅ 2. Update attributes EXACTLY as target
                    //foreach (var tgtAttr in targetDef.Attributes())
                    //{
                    //    el.SetAttributeValue(tgtAttr.Name, tgtAttr.Value);
                    //}
                    //el.Name = el.Name.Namespace + targetDef.Name.LocalName;
                }
            }

            using var writer = new StreamWriter(path, false, Encoding.UTF8);
            doc.Save(writer, SaveOptions.DisableFormatting);
            //System.IO.File.WriteAllText(path, doc.ToString(SaveOptions.DisableFormatting));

            var output = doc.ToString(SaveOptions.DisableFormatting);
            return Content(output, "application/xhtml+xml");
        }

        [HttpPost]
        public IActionResult ApplyGroupMapping([FromBody] ExactGroupMappingRequest req)
        {
            var xhtmlFolder = HttpContext.Session.GetString("XhtmlFolder");
            var epubRoot = Path.Combine(
                _env.ContentRootPath,
                "epub-work",
                req.JobId,
                "extracted",
                xhtmlFolder,
                "xhtml"
            );

            var updatedFiles = new List<string>();

            foreach (var relPath in req.Files)
            {
                var fullPath = Path.Combine(epubRoot, relPath);
                if (!System.IO.File.Exists(fullPath)) continue;
                var xhtml = System.IO.File.ReadAllText(fullPath, Encoding.UTF8);

                var doc = XDocument.Parse(xhtml, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);

                bool fileChanged = false;

                //foreach (var map in req.Mappings)
                //{
                //    var elements = doc.Descendants()
                //        .Where(e => e.Name.LocalName == map.Source)
                //        .ToList();

                //    foreach (var el in elements)
                //    {
                //        el.Name = el.Name.Namespace + map.Target;
                //    }
                //}


                foreach (var map in req.Mappings)
                {
                    var sourceDef = map.Source;
                    var sourceClass = map.SourceClass;
                    var targetDef = map.Target;

                    var matches = doc.Descendants()
                        .Where(e =>
                            e.Name.LocalName == sourceDef &&
                            ClassMatches(e, sourceClass))
                        .ToList();

                    foreach (var el in matches)
                    {
                        if (el.Name.LocalName != targetDef)
                        {
                            el.Name = el.Name.Namespace + targetDef;
                            fileChanged = true;
                        }
                        // ✅ 2. Update attributes EXACTLY as target
                        //foreach (var tgtAttr in targetDef.Attributes())
                        //{
                        //    el.SetAttributeValue(tgtAttr.Name, tgtAttr.Value);
                        //}
                        //el.Name = el.Name.Namespace + targetDef.Name.LocalName;
                    }
                }

                if (fileChanged)
                {
                    System.IO.File.WriteAllText(
                        fullPath,
                        doc.ToString(SaveOptions.DisableFormatting)
                    );

                    updatedFiles.Add(relPath); // ✅ track updated file
                }

            }

            var path = Path.Combine(
               _env.ContentRootPath,
               "epub-work",
               req.JobId,
               "extracted",
               xhtmlFolder,
               "xhtml",
               req.File
           );

            var xhtmlString = System.IO.File.ReadAllText(path, Encoding.UTF8);

            //return Content(xhtmlText, "application/xhtml+xml");
            return Ok(new
            {
                updatedFiles,
                // optional: reloaded file content
                xhtmlText = xhtmlString
            });
        }

        [HttpPost]
        public IActionResult SetParentTag([FromBody] SetParentTag tag)
        {
            var xhtmlFolder = HttpContext.Session.GetString("XhtmlFolder");
            var tagPath = Path.Combine(
                _env.ContentRootPath,
                "epub-work",
                tag.JobId,
                "extracted",
                xhtmlFolder,
                "xhtml",
                tag.File
            );

            var xhtmlText = System.IO.File.ReadAllText(tagPath, Encoding.UTF8);

            var doc = XDocument.Parse(
                xhtmlText,
                LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo
            );


            var matches = doc.Descendants()
            .Where(e =>
                e.Name.LocalName == tag.Tag &&
                ClassMatches(e, tag.Class))
            .ToList();

            if (!matches.Any()) return null;

            XNamespace ns = matches.First().Name.Namespace;

            // 🔑 GROUP BY PARENT
            var groups = matches
                .GroupBy(e => e.Parent)
                .ToList();

            foreach (var group in groups)
            {
                var parent = group.Key;
                var elements = group.ToList();

                if (parent.Name.LocalName == tag.parentTag)
                    continue;

                // create wrapper
                var wrapper = new XElement(ns + tag.parentTag);

                // insert wrapper before FIRST element of THIS group
                elements.First().AddBeforeSelf(wrapper);

                // move elements (SAFE)
                foreach (var el in elements)
                {
                    el.Remove();
                    wrapper.Add(el);
                }
            }

            using var writer = new StreamWriter(tagPath, false, Encoding.UTF8);
            doc.Save(writer, SaveOptions.DisableFormatting);

            var output = doc.ToString(SaveOptions.DisableFormatting);
            return Content(output, "application/xhtml+xml");
        }

        [HttpPost]
        public IActionResult FindTagOccurrences([FromBody] FindTagRequest req)
        {
            var xhtmlFolder = HttpContext.Session.GetString("XhtmlFolder");
            var basePath = Path.Combine(
                _env.ContentRootPath,
                "epub-work",
                req.JobId,
                "extracted",
                xhtmlFolder,
                "xhtml"
            );

            var result = new List<TagFileInfo>();

            foreach (var file in Directory.GetFiles(basePath, "*.xhtml", SearchOption.AllDirectories))
            {
                var text = System.IO.File.ReadAllText(file, Encoding.UTF8);

                var doc = XDocument.Parse(
                    text,
                    LoadOptions.PreserveWhitespace
                );

                //var count = doc.Descendants()
                //    .Count(e => e.Name.LocalName == req.TagName);

                var elements = doc.Descendants()
                        .Where(e => e.Name.LocalName == req.TagName)
                        .ToList();

                var contents = elements
                            .Select(e => e.Value.Trim())
                            .ToList();

                if (elements.Any())
                {
                    result.Add(new TagFileInfo
                    {
                        FileName = Path.GetFileName(file),
                        //FullPath = Path.GetRelativePath(basePath, file),
                        Contents = elements.Select(e => e.Value.Trim()).ToList()
                        //Count = count
                    });
                }
            }

            return Json(result);
        }

        [HttpPost]
        public IActionResult ExtractTags([FromBody] ApplyTagMappingRequest request)
        {
            var doc = XDocument.Parse(request.Xhtml);

            var result = doc
            .Descendants()
            .Select(e => new ElementSignature
            {
                Tag = e.Name.LocalName,
                Attributes = e.Attributes()
                    .Select(a => new AttributePair
                    {
                        Name = a.Name.LocalName,
                        Value = a.Value
                    })
                    .OrderBy(a => a.Name)
                    .ToList()
            })
            .GroupBy(e =>
                e.Tag + "|" +
                string.Join(";", e.Attributes.Select(a => $"{a.Name}={a.Value}"))
            )
            .Select(g => g.First())
            .OrderBy(e => e.Tag)
            .ToList();

            return Json(result);
        }

        public IActionResult DownloadEpub(string jobId)
        {
            var opfDocument = HttpContext.Session.GetString("opfDocument");
            var xhtmlFolder = HttpContext.Session.GetString("XhtmlFolder");
            var extractedPath = Path.Combine(
                _env.ContentRootPath,
                "epub-work",
                jobId,
                "extracted"
            );

            if (!Directory.Exists(extractedPath))
                return NotFound();

            string epubPath = Path.Combine(extractedPath, xhtmlFolder);

            string opfFilePath = opfDocument;//Path.Combine(epubPath, "9781637429419.opf");

            //OPF
            changeAccessibleTaggingOPF(opfFilePath);

            //NAV
            var navFile = Directory
            .EnumerateFiles(epubPath, "nav.xhtml", SearchOption.AllDirectories)
            .FirstOrDefault();
            navFile = Path.Combine(epubPath, navFile);
            changeAccessibleTaggingNAV(navFile);
            var pageListItems = GetPageListLi(navFile);

            //NCX
            var ncxFile = Directory
            .EnumerateFiles(epubPath, "*.ncx", SearchOption.AllDirectories)
            .FirstOrDefault();
            ncxFile = Path.Combine(epubPath, ncxFile);
            changeAccessibleTaggingNCX(ncxFile, pageListItems);


            //Cover.xhtml
            var xhtmlFiles = Directory.GetFiles(
                            epubPath,
                            "*.xhtml",
                            SearchOption.AllDirectories
                        );
            string xhtmlPath = string.Empty;
            if (xhtmlFiles.Length > 2)
            {
                xhtmlPath = Path.GetDirectoryName(xhtmlFiles[2]);
            }

            string coverxhtml = Path.Combine(
                   xhtmlPath,
                   "00_Cover.xhtml"
               );

            var coverCont = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE html>\n<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\" xml:lang=\"en-us\" lang=\"en-us\">\n<head>\n<title>Cover</title>\n<meta charset=\"utf-8\"/>\n<link rel=\"stylesheet\" type=\"text/css\" href=\"../css/epub.css\"/>\n</head>\n<body epub:type=\"cover\" id=\"sec-cover001\">\n<figure class=\"cover_image\"><img alt=\"\" id=\"coverimage\" role=\"doc-cover\" src=\"../img/cover.jpg\"/></figure>\n</body>\n</html>";
            System.IO.File.WriteAllText(coverxhtml, coverCont);

            //css file
            var cssFile = Directory
            .EnumerateFiles(epubPath, "*.css", SearchOption.AllDirectories)
            .FirstOrDefault();
            cssFile = Path.Combine(epubPath, cssFile);
            ConvertDisplayToClass(cssFile, xhtmlFiles);


            //XHtml file clean up
            changeAccessibleTaggingXHtml(xhtmlFiles);

            var epubName = $"Accessible_{jobId}.epub";
            var tempZip = Path.Combine(Path.GetTempPath(), epubName);

            if (System.IO.File.Exists(tempZip))
                System.IO.File.Delete(tempZip);

            using (var zip = ZipFile.Open(tempZip, ZipArchiveMode.Create))
            {
                // 🔴 1. Add mimetype FIRST and UNCOMPRESSED
                var mimePath = Path.Combine(extractedPath, "mimetype");
                var mimeEntry = zip.CreateEntry("mimetype", CompressionLevel.NoCompression);

                using (var entryStream = mimeEntry.Open())
                using (var fileStream = System.IO.File.OpenRead(mimePath))
                {
                    fileStream.CopyTo(entryStream);
                }

                // 🔴 2. Add rest of files (compressed)
                foreach (var file in Directory.GetFiles(extractedPath, "*", SearchOption.AllDirectories))
                {
                    if (Path.GetFileName(file).Equals("mimetype", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var entryName = Path.GetRelativePath(extractedPath, file)
                                        .Replace("\\", "/");

                    zip.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
                }
            }

            var bytes = System.IO.File.ReadAllBytes(tempZip);
            return File(bytes, "application/epub+zip", epubName);
        }


        public static void ConvertDisplayToClass(string cssFile, string[] xhtmlFiles)
        {
            var css = System.IO.File.ReadAllText(cssFile, Encoding.UTF8);
            string updatedCss = ConvertLogic(css, xhtmlFiles);
            System.IO.File.WriteAllText(cssFile, updatedCss);
        }

        static string ConvertLogic(string cssCont, string[] xhtmlFiles)
        {
            var ruleRegex = new Regex(
                    @"(?<selector>[^{]+)\{(?<body>[^}]+)\}",
                    RegexOptions.Singleline);
            cssCont = ruleRegex.Replace(cssCont, match =>
            {
                string selector = match.Groups["selector"].Value.Trim();
                string body = match.Groups["body"].Value;

                // Find display value
                var displayMatch = Regex.Match(
                    body,
                    @"display\s*:\s*([a-zA-Z0-9_-]+)\s*;",
                    RegexOptions.IgnoreCase);

                if (!displayMatch.Success)
                    return match.Value; // no display → no change

                string newClass = displayMatch.Groups[1].Value;

                // Extract old class (p.C319 → C319)
                var classMatch = Regex.Match(selector, @"\.([a-zA-Z0-9_-]+)");
                if (!classMatch.Success)
                    return match.Value;

                string oldClass = classMatch.Groups[1].Value;

                // Replace selector class (p.C312 → p.halftitle)
                selector = Regex.Replace(
                    selector,
                    @"\.[a-zA-Z0-9_-]+",
                    "." + newClass);

                // Remove display property
                body = Regex.Replace(
                    body,
                    @"\s*display\s*:\s*[a-zA-Z0-9_-]+\s*;\s*",
                    "");

                foreach (var file in xhtmlFiles)
                {
                    var doc = XDocument.Load(file, LoadOptions.PreserveWhitespace);
                    var elements = doc
                           .Descendants()
                           .Where(e =>
                               e.Attribute("class") != null &&
                               e.Attribute("class")!.Value
                                   .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                                   .Contains(oldClass))
                           .ToList();

                    foreach (var el in elements)
                    {
                        var classes = el.Attribute("class")!.Value
                            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                            .ToList();

                        classes.Remove(oldClass);
                        classes.Add(newClass);
                        el.SetAttributeValue("class", string.Join(" ", classes));
                    }
                    doc.Save(file);
                }
                return $"{selector} {{\n{body}\n}}";
            });
            return cssCont;
        }

        public static void changeAccessibleTaggingOPF(string opfFilePath)
        {
            if (!System.IO.File.Exists(opfFilePath))
                throw new FileNotFoundException("OPF file not found.", opfFilePath);

            var doc = XDocument.Load(opfFilePath, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);

            XNamespace xmlns = XNamespace.Xmlns;
            XNamespace dc = "http://purl.org/dc/elements/1.1/";
            XNamespace opf = "http://www.idpf.org/2007/opf";

            var package = doc.Root;
            if (package == null)
                throw new InvalidDataException("Invalid OPF file.");

            if (package.Attribute(xmlns + "dcterms") == null)
            {
                package.Add(
                    new XAttribute(
                        xmlns + "dcterms",
                        "http://purl.org/dc/terms/"
                    )
                );
            }

            var dcSourceElements = doc
                .Descendants(dc + "source")
                .ToList();
            dcSourceElements.ForEach(e => e.Remove());

            var dcIdentifier = doc
                .Descendants(dc + "identifier")
                .ToList();
            dcIdentifier.ForEach(e => e.SetAttributeValue("id", e.Value.Trim()));

            var metadata = doc
           .Root?
           .Elements(opf + "metadata")
           .FirstOrDefault();

            var metaElements = new List<XElement>
        {
            new XElement(opf + "meta",
                new XAttribute("name", "cover"),
                new XAttribute("content", "cover-image")
            ),

            new XElement(opf + "meta",
                new XAttribute("property", "dcterms:modified"),
                DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
            ),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessMode"), "textual"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessMode"), "visual"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessModeSufficient"), "textual,visual"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessibilityFeature"), "alternativeText"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessibilityFeature"), "pageBreakMarkers"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessibilityFeature"), "readingOrder"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessibilityFeature"), "structuralNavigation"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessibilityFeature"), "tableOfContents"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessibilityFeature"), "ARIA"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessibilityFeature"), "index"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessibilityHazard"), "none"),
            new XElement(opf + "meta",
                new XAttribute("property", "schema:accessibilitySummary"),
                "The publication contains alternative text for some complex diagrams. The publication meets WCAG 2.2 Level AA."
            ),
            new XElement(opf + "meta",
                new XAttribute("property", "dcterms:conformsTo"),
                "EPUB Accessibility 1.1 - WCAG 2.2 Level AA"
            ),
            new XElement(opf + "meta",
                new XAttribute("property", "a11y:certifiedBy"),
                "Bloomsbury Publishing"
            ),
            new XElement(opf + "meta",
                new XAttribute("property", "rendition:layout"), "reflowable"),
            new XElement(opf + "meta",
                new XAttribute("property", "rendition:orientation"), "auto")
        };

            foreach (var meta in metaElements)
            {
                metadata.Add(meta);
                metadata.Add(new XText(Environment.NewLine));
            }

            var itemrefCover = doc
                   .Descendants(opf + "itemref")
                   .FirstOrDefault(e => (string)e.Attribute("idref") == "nav_00");
            if (itemrefCover != null)
            {
                itemrefCover.SetAttributeValue("idref", "cover");
                itemrefCover.SetAttributeValue("linear", "no");
            }

            var itemrefs = doc.Descendants(opf + "itemref").ToList();
            foreach (var itemref in itemrefs)
            {
                if (itemref.Attribute("linear") == null)
                    itemref.SetAttributeValue("linear", "yes");
            }

            var spine = package.Element(opf + "spine");
            var guide = new XElement(opf + "guide",
                 new XElement(opf + "reference",
                     new XAttribute("type", "cover"),
                     new XAttribute("title", "Cover"),
                     new XAttribute("href", "xhtml/00_Cover.xhtml")
                 ),
                 new XText(Environment.NewLine),
                 new XElement(opf + "reference",
                     new XAttribute("type", "toc"),
                     new XAttribute("title", "Table of Contents"),
                     new XAttribute("href", "xhtml/toccontent.xhtml#tocaa")
                 ),
                 new XText(Environment.NewLine),
                 new XElement(opf + "reference",
                     new XAttribute("type", "text"),
                     new XAttribute("title", "Start Reading"),
                     new XAttribute("href", "xhtml/chapterstart.xhtml#sec_prologue")
                 ),
                 new XText(Environment.NewLine)
             );

            spine.AddAfterSelf(guide);

            // Save once
            doc.Save(opfFilePath);
        }

        public static void changeAccessibleTaggingNCX(string ncxFilePath, List<XElement> liItems)
        {
            var doc = XDocument.Load(ncxFilePath, LoadOptions.PreserveWhitespace);
            XNamespace ncx = "http://www.daisy.org/z3986/2005/ncx/";
            var navMap = doc
            .Descendants(ncx + "navMap")
            .FirstOrDefault();

            navMap.Elements(ncx + "navPoint")
              .Where(np => (string)np.Attribute("id") == "nav0")
              .Remove();

            var navPoint = new XElement(ncx + "navPoint",
                new XAttribute("id", "nav0"),
                new XAttribute("playOrder", "0"),
                new XText(Environment.NewLine),
                new XElement(ncx + "navLabel",
                    new XElement(ncx + "text", "Cover")
                ),
                new XText(Environment.NewLine),
                new XElement(ncx + "content",
                    new XAttribute("src", "xhtml/00_Cover.xhtml")
                ),
                new XText(Environment.NewLine)
            );

            var firstNavPoint = navMap.Elements(ncx + "navPoint").FirstOrDefault();
            if (firstNavPoint != null)
                firstNavPoint.AddBeforeSelf(navPoint);
            else
                navMap.Add(navPoint);
            List<XElement> pageTargets = new List<XElement>();

            var lastPlayOrder = doc
                    .Descendants(ncx + "navPoint")
                    .Select(np => (int?)np.Attribute("playOrder"))
                    .Max() ?? 0;
            int nextPlayOrder = lastPlayOrder + 1;

            foreach (var li in liItems)
            {
                var link = li.Element(li.Name.Namespace + "a");
                if (link == null) continue;

                var href = (string)link.Attribute("href");
                var label = link.Value;

                var pageTarget = new XElement(ncx + "pageTarget",
                    new XAttribute("type", "normal"),
                    new XAttribute("playOrder", nextPlayOrder), // set later if needed
                    new XAttribute("value", label),
                    new XAttribute("id", "page_" + label),
                    new XText(Environment.NewLine),
                    new XElement(ncx + "navLabel",
                        new XElement(ncx + "text", label)
                    ),
                    new XText(Environment.NewLine),
                    new XElement(ncx + "content",
                        new XAttribute("src", href.Replace("../", ""))
                    ),
                    new XText(Environment.NewLine)
                );
                nextPlayOrder++;
                pageTargets.Add(pageTarget);
            }

            var package = doc.Root;
            var pageList = new XElement(ncx + "pageList");
            package.Add(pageList);

            foreach (var li in pageTargets)
            {
                pageList.Add(new XElement(li));
            }

            //Console.WriteLine(doc);
            doc.Save(ncxFilePath);
        }

        public static void changeAccessibleTaggingNAV(string navFilePath)
        {
            var doc = XDocument.Load(navFilePath, LoadOptions.PreserveWhitespace);
            XNamespace xmlNs = XNamespace.Xml;
            XNamespace xhtml = "http://www.w3.org/1999/xhtml";
            XNamespace epub = "http://www.idpf.org/2007/ops";

            var navroot = doc.Root;
            var xmlLang = (string)navroot.Attribute(xmlNs + "lang");
            navroot.SetAttributeValue("lang", xmlLang);

            var titleElement = doc
            .Descendants(xhtml + "title")
            .FirstOrDefault();
            titleElement.Value = "Table of Contents";

            var navToc = doc
            .Descendants(xhtml + "nav")
            .FirstOrDefault(n =>
                (string)n.Attribute(epub + "type") == "toc"
            );

            if (navToc != null)
            {
                navToc.SetAttributeValue("aria-labelledby", "toc");
                navToc.SetAttributeValue("role", "doc-toc");
            }

            var navCoverli = new XElement(xhtml + "li",
                new XElement(xhtml + "a",
                    new XAttribute("href", "../xhtml/00_Cover.xhtml"),
                    new XText("Cover")
                )
            );

            var navTOCOL = navToc.Element(xhtml + "ol");

            var firstNavPoint = navTOCOL.Elements(xhtml + "li").FirstOrDefault();
            if (firstNavPoint != null)
                firstNavPoint.AddBeforeSelf(navCoverli);
            else
                navTOCOL.Add(navCoverli);

            var navTocPage = doc
            .Descendants(xhtml + "nav")
            .FirstOrDefault(n =>
                (string)n.Attribute(epub + "type") == "page-list"
            );

            if (navTocPage != null)
            {
                navTocPage.SetAttributeValue("aria-label", "Print Page List");
                navTocPage.SetAttributeValue("class", "hidden_content");
                navTocPage.SetAttributeValue("hidden", "hidden");
                navTocPage.SetAttributeValue("role", "doc-pagelist");
            }

            var navlandmark = new XElement(xhtml + "nav",
                new XAttribute("class", "hidden_content"),
                new XAttribute(epub + "type", "landmarks"),
                new XAttribute("hidden", "hidden"),
                new XText(Environment.NewLine),
                new XElement(xhtml + "ol",
                    new XText(Environment.NewLine),
                    new XElement(xhtml + "li",
                    new XElement(xhtml + "a",
                    new XAttribute(epub + "type", "cover"),
                    new XAttribute("href", "00_Cover.xhtml"),
                    new XText("Cover"))),
                    new XText(Environment.NewLine),
                    new XElement(xhtml + "li",
                    new XElement(xhtml + "a",
                    new XAttribute(epub + "type", "toc"),
                    new XAttribute("href", "04_toc.xhtml"),
                    new XText("Contents"))),
                    new XText(Environment.NewLine),
                    new XElement(xhtml + "li",
                    new XElement(xhtml + "a",
                    new XAttribute(epub + "type", "bodymatter"),
                    new XAttribute("href", "00_Cover.xhtml"),
                    new XText("Begin Reading")))
                ),
                new XText(Environment.NewLine)
            );

            var navBody = doc.Descendants(xhtml + "body");
            var navTypeToc = navBody.Elements(xhtml + "nav")
                .FirstOrDefault(n =>
                (string)n.Attribute(epub + "type") == "toc"
            );

            navTypeToc.AddAfterSelf(navlandmark);
            doc.Save(navFilePath);
            //Console.WriteLine(doc);
        }
        public static List<XElement> GetPageListLi(string xhtmlFilePath)
        {
            var doc = XDocument.Load(xhtmlFilePath, LoadOptions.PreserveWhitespace);

            XNamespace xhtml = "http://www.w3.org/1999/xhtml";
            XNamespace epub = "http://www.idpf.org/2007/ops";

            var liElements = doc
                .Descendants(xhtml + "nav")
                .Where(n => (string)n.Attribute(epub + "type") == "page-list")
                .Elements(xhtml + "ol")
                .Elements(xhtml + "li")
                .ToList();

            return liElements;
        }

        public static void changeAccessibleTaggingXHtml(string[] xhtmlFiles)
        {
            //XNamespace xmlNs = XNamespace.Xml;
            XNamespace xhtml = "http://www.w3.org/1999/xhtml";
            XNamespace epub = "http://www.idpf.org/2007/ops";

            foreach (var file in xhtmlFiles)
            {
                if (file.ToString().ToLower().Contains("nav.xhtml") || file.ToString().ToLower().Contains("cover.xhtml"))
                    continue;

                var doc = XDocument.Load(file, LoadOptions.PreserveWhitespace);

                XElement body = doc.Root?
                    .Element(xhtml + "body");

                if (body == null)
                    continue;

                doc
                    .Descendants(xhtml + "link")
                    .Where(n =>
                        (string)n.Attribute("href") == "page-template.xpgt")
                    .Remove();

                string titleText = doc
                .Descendants(xhtml + "title")
                .Select(t => t.Value.Trim())
                .FirstOrDefault();

                var sectionFactory = SectionMap
                    .FirstOrDefault(m => titleText.ToLower().Contains(m.Key))
                    .Value;

                if ((sectionFactory == null) && (titleText != null))
                {
                    sectionFactory = SectionMap
                    .FirstOrDefault(m => "chapter".Contains(m.Key))
                    .Value;
                }

                XElement section = sectionFactory();

                // EPUB namespace for epub:type
                //section.SetAttributeValue(XNamespace.Xmlns + "epub", epub);

                // Move all body children into section
                section.Add(body.Nodes());
                body.RemoveNodes();
                body.Add(section);

                //span page to page break
                var pageSpans = doc
                    .Descendants(xhtml + "span")
                    .Where(s => ((string)s.Attribute("id"))?.StartsWith("page_") == true)
                    .ToList();

                foreach (var span in pageSpans)
                {
                    string pageContent = span.Value.Trim();
                    string id = (string)span.Attribute("id");
                    var pageNumber = id.ToString().Split("_")[1];

                    var newSpan = new XElement(xhtml + "span",
                        new XAttribute("id", id),
                        new XAttribute("role", "doc-pagebreak"),
                        new XAttribute("aria-label", $"page {pageNumber}")
                    );

                    span.ReplaceWith(newSpan, new XText(pageContent));
                }

                //span id to a id
                var spanIDs = doc
                    .Descendants(xhtml + "span")
                    .Where(s => ((string)s.Attribute("id"))?.StartsWith("id_") == true)
                    .ToList();

                foreach (var span in spanIDs)
                {
                    string id = (string)span.Attribute("id");
                    string text = span.Value;

                    var newSpan = new XElement(xhtml + "a",
                        new XAttribute("id", id)
                    );

                    span.ReplaceWith(newSpan, new XText(text));
                }

                //a inside sup
                var footnoteParas = doc
                    .Descendants(xhtml + "p")
                    .Where(p =>
                        p.Attribute("class") != null &&
                        p.Attribute("class")!.Value
                            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                            .Contains("footnote"))
                    .ToList();

                foreach (var p in footnoteParas)
                {
                    var sup = p.Descendants(xhtml + "sup").FirstOrDefault();

                    var outerA = p.Descendants(xhtml + "a")
                                    .FirstOrDefault(a => a.Attribute("href") != null);

                    if (outerA == null)
                        continue;

                    var innerA = outerA.Descendants(xhtml + "a")
                                    .FirstOrDefault(a => a.Attribute("id") != null);

                    if (innerA == null)
                        continue;

                    string id = (string)innerA.Attribute("id");
                    string href = (string)outerA.Attribute("href");
                    string text = outerA.Value.Trim();

                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(href))
                        continue;

                    href = href.Replace(".html#", ".xhtml#");

                    var backlink = new XElement(xhtml + "a",
                        new XAttribute(epub + "type", "backlink"),
                        new XAttribute("href", href),
                        new XAttribute("id", id),
                        new XAttribute("role", "doc-backlink"),
                        text
                    );

                    if (sup != null)
                    {
                        sup.ReplaceNodes(backlink);
                    }
                    else
                    {
                        outerA.ReplaceWith(backlink);
                    }
                    //sup.ReplaceNodes(backlink);
                }

                //a inside a
                var supFootNodes = doc
                    .Descendants(xhtml + "sup")
                    .Where(s =>
                        s.Descendants(xhtml + "a").Count() >= 2)
                    .ToList();

                foreach (var sup in supFootNodes)
                {
                    var outerA = sup.Descendants(xhtml + "a")
                                    .FirstOrDefault(a => a.Attribute("href") != null);

                    var innerA = sup.Descendants(xhtml + "a")
                                    .FirstOrDefault(a => a.Attribute("id") != null);

                    if (outerA == null || innerA == null)
                        continue;

                    string id = (string)innerA.Attribute("id");
                    string href = (string)outerA.Attribute("href");
                    string text = outerA.Value.Trim();

                    if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(href))
                        continue;

                    href = href.Replace(".html#", ".xhtml#");

                    var noteref = new XElement(xhtml + "a",
                        new XAttribute(epub + "type", "noteref"),
                        new XAttribute("href", href),
                        new XAttribute("id", id),
                        new XAttribute("role", "doc-noteref"),
                        text
                    );

                    sup.ReplaceNodes(noteref);
                }

                //superscript
                var supTags = doc
                    .Descendants(xhtml + "sup")
                    .ToList();

                foreach (var sup in supTags)
                {
                    var newSup = new XElement(xhtml + "span",
                        new XAttribute("class", "sup"),
                        sup.Nodes()
                    );

                    sup.ReplaceWith(newSup);
                }

                //subscript
                var subTags = doc
                    .Descendants(xhtml + "sub")
                    .ToList();

                foreach (var sub in subTags)
                {
                    var newSub = new XElement(xhtml + "span",
                        new XAttribute("class", "sub"),
                        sub.Nodes()
                    );

                    sub.ReplaceWith(newSub);
                }

                //smallcaps
                var smallTags = doc
                    .Descendants(xhtml + "small")
                    .ToList();

                foreach (var small in smallTags)
                {
                    var newSmall = new XElement(xhtml + "span",
                        new XAttribute("class", "Smallcaps"),
                        small.Nodes()
                    );

                    small.ReplaceWith(newSmall);
                }

                var newRoot = NormalizeToXhtml(doc.Root, xhtml);
                doc.ReplaceNodes(newRoot);

                //Console.WriteLine(doc);
                doc.Save(file);

                var output = new StringBuilder();
                var sectionStack = new Stack<int>();

                foreach (var line in System.IO.File.ReadLines(file, Encoding.UTF8))
                {
                    var m = Regex.Match(line, @"<H(\d+)", RegexOptions.IgnoreCase);

                    if ((m.Success) && (m.Groups[1].Value.ToString() != "1"))
                    {
                        int level = int.Parse(m.Groups[1].Value);

                        while (sectionStack.Count > 0 && sectionStack.Peek() >= level)
                        {
                            output.AppendLine("</section>");
                            sectionStack.Pop();
                        }

                        output.AppendLine("<section>");
                        sectionStack.Push(level);
                    }

                    output.AppendLine(line);
                }

                // Close remaining sections
                while (sectionStack.Count > 0)
                {
                    output.AppendLine("</section>");
                    sectionStack.Pop();
                }

                string fixedHtml = Regex.Replace(output.ToString(), @"(</body\s*>)(\s*)(</html\s*>)(\s*(</section\s*>[\r\n\s]*)+)", m =>
                {
                    string bodyClose = m.Groups[1].Value;
                    string htmlClose = m.Groups[3].Value;
                    string sections = m.Groups[4].Value;

                    // Move sections BEFORE </body>
                    return sections + bodyClose + htmlClose;
                },
                RegexOptions.IgnoreCase);

                // Write back
                System.IO.File.WriteAllText(file, fixedHtml, Encoding.UTF8);

            }
        }

        static XElement NormalizeToXhtml(XElement element, XNamespace xhtml)
        {
            return new XElement(
                xhtml + element.Name.LocalName,

                // keep attributes exactly as-is
                element.Attributes(),

                // recursively fix children
                element.Nodes().Select(n =>
                {
                    if (n is XElement e)
                        return NormalizeToXhtml(e, xhtml);
                    return n;
                })
            );
        }
        private static readonly Dictionary<string, Func<XElement>> SectionMap =
            new(StringComparer.OrdinalIgnoreCase)
            {

                ["halftitle page"] = () => new XElement("section",
                new XAttribute(epub + "type", "halftitlepage"),
                new XAttribute("id", "sec-htit_001")),

                ["title page"] = () => new XElement("section",
                new XAttribute(epub + "type", "titlepage"),
                new XAttribute("id", "sec-tit_001")),

                ["copyright page"] = () => new XElement("section",
                new XAttribute(epub + "type", "copyright-page"),
                new XAttribute("id", "copyright")),

                ["dedication"] = () => new XElement("section",
                new XAttribute(epub + "type", "dedication"),
                new XAttribute("role", "doc-dedication"),
                new XAttribute("aria-label", "dedication")),

                ["description"] = () => new XElement("section",
                new XAttribute(epub + "type", "description"),
                new XAttribute("role", "doc-description"),
                new XAttribute("aria-label", "description")),

                ["contents"] = () => new XElement("section",
                new XAttribute(epub + "type", "frontmatter toc"),
                new XAttribute("role", "doc-toc"),
                new XAttribute("aria-labelledby", "toc")),

                ["list of figures"] = () => new XElement("section",
                new XAttribute(epub + "type", "frontmatter toc"),
                new XAttribute("role", "doc-toc"),
                new XAttribute("aria-labelledby", "toc")),

                ["list of tables"] = () => new XElement("section",
                new XAttribute(epub + "type", "frontmatter toc"),
                new XAttribute("role", "doc-toc"),
                new XAttribute("aria-labelledby", "toc")),

                ["preface"] = () => new XElement("section",
                new XAttribute(epub + "type", "preface"),
                new XAttribute("role", "doc-preface"),
                new XAttribute("aria-labelledby", "preface")),

                ["foreword"] = () => new XElement("section",
                new XAttribute(epub + "type", "foreword"),
                new XAttribute("role", "doc-foreword"),
                new XAttribute("aria-labelledby", "foreword")),

                ["introduction"] = () => new XElement("section",
                new XAttribute(epub + "type", "introduction"),
                new XAttribute("role", "doc-introduction"),
                new XAttribute("aria-labelledby", "introduction")),

                ["part"] = () => new XElement("section",
                new XAttribute(epub + "type", "part"),
                new XAttribute("role", "doc-part"),
                new XAttribute("aria-labelledby", "pt01")),

                ["chapter"] = () => new XElement("section",
                new XAttribute(epub + "type", "chapter"),
                new XAttribute("role", "doc-chapter"),
                new XAttribute("aria-labelledby", "c01")),

                ["epigraph"] = () => new XElement("section",
                new XAttribute(epub + "type", "epigraph"),
                new XAttribute("role", "doc-epigraph"),
                new XAttribute("aria-label", "epigraph")),

                ["author"] = () => new XElement("section",
                new XAttribute(epub + "type", "backmatter"),
                new XAttribute("role", "doc-chapter"),
                new XAttribute("aria-labelledby", "author")),

                ["acknowledgments"] = () => new XElement("section",
                new XAttribute(epub + "type", "acknowledgments"),
                new XAttribute("role", "doc-acknowledgments"),
                new XAttribute("aria-label", "ack")),

                ["bibliography"] = () => new XElement("section",
                new XAttribute(epub + "type", "bibliography"),
                new XAttribute("role", "doc-bibliography"),
                new XAttribute("aria-label", "bibliography")),

                ["conclusion"] = () => new XElement("section",
                new XAttribute(epub + "type", "conclusion"),
                new XAttribute("role", "doc-conclusion"),
                new XAttribute("aria-label", "conclusion")),

                ["endnotes"] = () => new XElement("section",
                new XAttribute(epub + "type", "endnotes"),
                new XAttribute("role", "doc-endnotes"),
                new XAttribute("aria-label", "endnotes")),

                ["glossary"] = () => new XElement("section",
                new XAttribute(epub + "type", "glossary"),
                new XAttribute("role", "doc-glossary"),
                new XAttribute("aria-label", "glossary")),

                ["appendix"] = () => new XElement("section",
                new XAttribute(epub + "type", "appendix"),
                new XAttribute("role", "doc-appendix"),
                new XAttribute("aria-labelledby", "appendix01")),

                ["index"] = () => new XElement("section",
                new XAttribute(epub + "type", "index"),
                new XAttribute("role", "doc-index"),
                new XAttribute("aria-labelledby", "index"))
            };
    }
}