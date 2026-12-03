using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Services
{
    /// <summary>A document on the Docs page: its newest version (without the page itself) and how many versions it has.</summary>
    public record DocSummary(Doc Doc, int Versions, int LatestVersionId, string FileName, DateTimeOffset UpdatedOn, string UpdatedBy);

    /// <summary>
    /// The group's Docs: HTML documents kept for reference, filed by project. Documents from cards approved as finished
    /// arrive by themselves (approved); anyone can also add a document. Anyone can change or remove documents that aren't
    /// approved; approved ones only supervisors can. Every change is kept as a new version.
    /// </summary>
    public class DocService
    {
        public const int MaxTitle = 200;

        private readonly IApplicationDbContextFactory _dbFactory;

        public DocService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>Whether someone can change or remove a document: anyone if it isn't approved, otherwise supervisors.</summary>
        public static bool CanManage(Doc doc, bool isSupervisor) => isSupervisor || !doc.IsApproved;

        /// <summary>The group's documents, newest changes first. <paramref name="search"/> matches the title, file or project.</summary>
        public async Task<List<DocSummary>> GetAsync(int groupId, string search = null)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<Doc> docs = await db.Docs.AsNoTracking()
                .Include(d => d.Project)
                .Include(d => d.TaskCard)
                .Where(d => d.GroupId == groupId)
                .ToListAsync();
            var versions = (await db.DocVersions
                    .Where(v => v.Doc.GroupId == groupId)
                    .Select(v => new { v.Id, v.DocId, v.FileName, v.CreatedOn, v.CreatedByName })
                    .ToListAsync())
                .GroupBy(v => v.DocId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Id).ToList());

            search = search?.Trim();
            return docs
                .Where(d => versions.ContainsKey(d.Id))
                .Select(d =>
                {
                    var latest = versions[d.Id][0];
                    return new DocSummary(d, versions[d.Id].Count, latest.Id, latest.FileName, latest.CreatedOn, latest.CreatedByName);
                })
                .Where(s => string.IsNullOrEmpty(search) ||
                            new[] { s.Doc.Title, s.FileName, s.Doc.Project?.Name, s.Doc.TaskCard?.Title }
                                .Any(t => t != null && t.Contains(search, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(s => s.UpdatedOn)
                .ToList();
        }

        /// <summary>A document's versions, newest first (without the pages themselves).</summary>
        public async Task<List<DocVersion>> GetVersionsAsync(int groupId, int docId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.DocVersions.AsNoTracking()
                .Where(v => v.DocId == docId && v.Doc.GroupId == groupId)
                .OrderByDescending(v => v.Id)
                .Select(v => new DocVersion
                {
                    Id = v.Id, DocId = v.DocId, Number = v.Number, FileName = v.FileName, FromApprovedCard = v.FromApprovedCard,
                    CreatedOn = v.CreatedOn, CreatedByName = v.CreatedByName
                })
                .ToListAsync();
        }

        /// <summary>A version's page, for the viewer's private link (which has already checked who may see it).</summary>
        public async Task<(byte[] Data, string FileName)?> GetVersionPageAsync(int versionId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            var page = await db.DocVersions.AsNoTracking()
                .Where(v => v.Id == versionId)
                .Select(v => new { v.Data, v.FileName })
                .FirstOrDefaultAsync();
            return page == null ? null : (page.Data, page.FileName);
        }

        /// <summary>
        /// Adds a document straight to Docs (anyone can), with any pictures it points at put into the page.
        /// Not approved: it didn't come from a card a supervisor approved.
        /// </summary>
        public async Task<(Result Result, int DocId)> AddAsync(int groupId, string title, int? projectId, NewFile page,
            IReadOnlyList<NewFile> pictures = null)
        {
            Result check = CheckPage(page);
            if (!check.Success)
            {
                return (check, 0);
            }
            title = TitleOrFromFile(title, page.Name);
            if (title.Length > MaxTitle)
            {
                return (Result.Fail($"Keep the title under {MaxTitle} characters."), 0);
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            var doc = new Doc
            {
                GroupId = groupId,
                Title = title,
                ProjectId = await ProjectInGroupAsync(db, groupId, projectId),
                Versions = [new DocVersion { Number = 1, FileName = page.Name, Data = await WithPicturesAsync(page, pictures) }]
            };
            db.Docs.Add(doc);
            await db.SaveChangesAsync();
            return (Result.Ok(), doc.Id);
        }

        /// <summary>Uploads a new version of a document (anyone for documents that aren't approved, otherwise supervisors).</summary>
        public async Task<Result> AddVersionAsync(int groupId, int docId, NewFile page, IReadOnlyList<NewFile> pictures, bool isSupervisor)
        {
            Result check = CheckPage(page);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            Doc doc = await db.Docs.FirstOrDefaultAsync(d => d.Id == docId && d.GroupId == groupId);
            if (doc == null)
            {
                return NotFound;
            }
            if (!CanManage(doc, isSupervisor))
            {
                return OnlySupervisors;
            }

            int number = await db.DocVersions.Where(v => v.DocId == docId).MaxAsync(v => (int?)v.Number) ?? 0;
            db.DocVersions.Add(new DocVersion { DocId = docId, Number = number + 1, FileName = page.Name, Data = await WithPicturesAsync(page, pictures) });
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Renames a document or files it under another project.</summary>
        public async Task<Result> UpdateAsync(int groupId, int docId, string title, int? projectId, bool isSupervisor)
        {
            title = title?.Trim() ?? "";
            if (title.Length == 0)
            {
                return Result.Fail("Give the document a title.");
            }
            if (title.Length > MaxTitle)
            {
                return Result.Fail($"Keep the title under {MaxTitle} characters.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            Doc doc = await db.Docs.FirstOrDefaultAsync(d => d.Id == docId && d.GroupId == groupId);
            if (doc == null)
            {
                return NotFound;
            }
            if (!CanManage(doc, isSupervisor))
            {
                return OnlySupervisors;
            }

            doc.Title = title;
            doc.ProjectId = await ProjectInGroupAsync(db, groupId, projectId);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Removes a document and all its versions (the card it came from, if any, isn't touched).</summary>
        public async Task<Result> DeleteAsync(int groupId, int docId, bool isSupervisor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            Doc doc = await db.Docs.FirstOrDefaultAsync(d => d.Id == docId && d.GroupId == groupId);
            if (doc == null)
            {
                return Result.Ok(); // already gone
            }
            if (!CanManage(doc, isSupervisor))
            {
                return OnlySupervisors;
            }

            await db.DocVersions.Where(v => v.DocId == docId).ExecuteDeleteAsync();
            db.Docs.Remove(doc);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        // ---------- from cards ----------

        /// <summary>
        /// Puts a card's HTML documents into Docs (called when a supervisor approves the card as finished): a new approved
        /// document for each one, or a new version if the card was approved before. Pictures on the card that a document
        /// points at are put into its page. Saved by the caller.
        /// </summary>
        public static async Task PublishCardAsync(IApplicationDbContext db, TaskCard card)
        {
            // The newest copy of each document on the card (fixes are often added again with a comment)
            var latest = (await db.TaskAttachments
                    .Where(a => a.TaskCardId == card.Id && a.ContentType == "text/html" && a.Data != null)
                    .Select(a => new { a.Id, a.Name })
                    .ToListAsync())
                .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.MaxBy(a => a.Id))
                .ToList();
            if (latest.Count == 0)
            {
                return;
            }

            // The card's pictures, for putting into the pages
            var pictures = await db.TaskAttachments
                .Where(a => a.TaskCardId == card.Id && a.Data != null && a.ContentType.StartsWith("image/"))
                .Select(a => new { a.Id, a.Name, a.Data, a.ContentType })
                .ToListAsync();
            Task<(byte[] Data, string ContentType)?> FindPicture(string path)
            {
                string wanted = DocumentPictures.FileNameOf(path);
                var match = pictures.Where(p => string.Equals(p.Name, wanted, StringComparison.OrdinalIgnoreCase)).MaxBy(p => p.Id)
                            ?? pictures.Where(p => DocumentPictures.SameBaseName(p.Name, wanted)).MaxBy(p => p.Id);
                return Task.FromResult(match == null ? null : ((byte[], string)?)(match.Data, match.ContentType));
            }

            List<Doc> existing = await db.Docs.Where(d => d.TaskCardId == card.Id).ToListAsync();
            foreach (var file in latest)
            {
                byte[] data = await db.TaskAttachments.Where(a => a.Id == file.Id).Select(a => a.Data).FirstAsync();
                byte[] page = await DocumentPictures.InlineAsync(data, FindPicture);

                Doc doc = existing.FirstOrDefault(d => string.Equals(d.SourceFileName, file.Name, StringComparison.OrdinalIgnoreCase));
                if (doc == null)
                {
                    doc = new Doc
                    {
                        GroupId = card.GroupId,
                        Title = TitleOrFromFile(null, file.Name),
                        ProjectId = card.ProjectId,
                        TaskCardId = card.Id,
                        SourceFileName = file.Name,
                        IsApproved = true
                    };
                    db.Docs.Add(doc);
                    doc.Versions.Add(new DocVersion { Number = 1, FileName = file.Name, Data = page, FromApprovedCard = true });
                }
                else
                {
                    doc.IsApproved = true;
                    int number = await db.DocVersions.Where(v => v.DocId == doc.Id).MaxAsync(v => (int?)v.Number) ?? 0;
                    db.DocVersions.Add(new DocVersion { Doc = doc, Number = number + 1, FileName = file.Name, Data = page, FromApprovedCard = true });
                }
            }
        }

        // ---------- helpers ----------

        private static readonly Result NotFound = Result.Fail("That document could not be found. It may have been removed.");
        private static readonly Result OnlySupervisors = Result.Fail("This document was approved, so only a supervisor can change or remove it.");

        private static Result CheckPage(NewFile page)
        {
            if (page?.Data == null || page.Data.Length == 0)
            {
                return Result.Fail("Choose an HTML document to add.");
            }
            if (TaskService.FileType(page.Name) != "text/html")
            {
                return Result.Fail("Docs holds HTML documents (.html). Add other files to a card instead.");
            }
            if (page.Data.Length > TaskService.MaxFileBytes)
            {
                return Result.Fail($"That document is too big. Documents can be up to {TaskService.MaxFileBytes / 1_000_000} MB.");
            }
            return Result.Ok();
        }

        /// <summary>The page with the pictures that came with it put in (matched by file name, like on a card).</summary>
        private static async Task<byte[]> WithPicturesAsync(NewFile page, IReadOnlyList<NewFile> pictures)
        {
            List<NewFile> images = (pictures ?? []).Where(p => TaskService.FileType(p.Name)?.StartsWith("image/") == true).ToList();
            if (images.Count == 0)
            {
                return page.Data;
            }
            return await DocumentPictures.InlineAsync(page.Data, path =>
            {
                string wanted = DocumentPictures.FileNameOf(path);
                NewFile match = images.FirstOrDefault(p => string.Equals(p.Name, wanted, StringComparison.OrdinalIgnoreCase))
                                ?? images.FirstOrDefault(p => DocumentPictures.SameBaseName(p.Name, wanted));
                return Task.FromResult(match == null ? null : ((byte[], string)?)(match.Data, TaskService.FileType(match.Name)));
            });
        }

        /// <summary>The title given, or one made from the file name: "MudBlazor-Installation-Enhanced.html" → "MudBlazor Installation Enhanced".</summary>
        public static string TitleOrFromFile(string title, string fileName)
        {
            if (!string.IsNullOrWhiteSpace(title))
            {
                return title.Trim();
            }
            string name = Path.GetFileNameWithoutExtension(fileName ?? "").Replace('-', ' ').Replace('_', ' ').Trim();
            return name.Length == 0 ? "Untitled document" : name;
        }

        private static async Task<int?> ProjectInGroupAsync(IApplicationDbContext db, int groupId, int? projectId) =>
            projectId is int id && await db.TaskProjects.AnyAsync(p => p.Id == id && p.GroupId == groupId) ? id : null;
    }
}
