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
    /// <summary>A file in Docs: its newest version (without what's in it) and how many versions it has.</summary>
    public record DocSummary(Doc Doc, int Versions, int LatestVersionId, string FileName, DateTimeOffset UpdatedOn, string UpdatedBy, int OpenFeedback = 0)
    {
        /// <summary>What kind of file the newest version is ("text/html", "image/png"...).</summary>
        public string ContentType => TaskService.FileType(FileName);

        public bool IsPage => ContentType == "text/html";

        public bool IsPicture => ContentType?.StartsWith("image/") == true;
    }

    /// <summary>Everything in a group's Docs: its folders and files (without what's in the files).</summary>
    public record DocLibrary(List<DocFolder> Folders, List<DocSummary> Docs)
    {
        public DocFolder Find(int? folderId) => folderId is int id ? Folders.FirstOrDefault(f => f.Id == id) : null;

        /// <summary>The folders inside a folder (null: the top of Docs): projects first, then by name, Pictures last.</summary>
        public List<DocFolder> FoldersIn(int? parentId) => Folders
            .Where(f => f.ParentId == parentId)
            .OrderBy(f => f.IsPictures)
            .ThenBy(f => f.ProjectId == null)
            .ThenBy(DocService.FolderName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        /// <summary>The files in a folder (null: the top of Docs), by title.</summary>
        public List<DocSummary> DocsIn(int? folderId) => Docs
            .Where(d => d.Doc.FolderId == folderId)
            .OrderBy(d => d.Doc.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        /// <summary>How many folders and files are straight inside a folder.</summary>
        public int CountIn(int folderId) => Folders.Count(f => f.ParentId == folderId) + Docs.Count(d => d.Doc.FolderId == folderId);

        /// <summary>The folders from the top of Docs down to this one (empty for the top itself).</summary>
        public List<DocFolder> PathTo(int? folderId)
        {
            var path = new List<DocFolder>();
            for (DocFolder f = Find(folderId); f != null && path.Count < 50; f = Find(f.ParentId))
            {
                path.Insert(0, f);
            }
            return path;
        }

        /// <summary>"MudBlazor docs › Install guide", or "Docs" for the top.</summary>
        public string PathText(int? folderId)
        {
            List<DocFolder> path = PathTo(folderId);
            return path.Count == 0 ? "Docs" : string.Join(" › ", path.Select(DocService.FolderName));
        }

        /// <summary>Whether <paramref name="folderId"/> is <paramref name="outerId"/> or somewhere inside it.</summary>
        public bool IsWithin(int? folderId, int outerId) => PathTo(folderId).Any(f => f.Id == outerId);

        /// <summary>Files and folders whose name (or file name, card, or where they are) has the text in it.</summary>
        public (List<DocFolder> Folders, List<DocSummary> Docs) Search(string text)
        {
            text = text?.Trim() ?? "";
            bool Has(string s) => s != null && s.Contains(text, StringComparison.OrdinalIgnoreCase);
            return (
                Folders.Where(f => Has(DocService.FolderName(f))).OrderBy(DocService.FolderName).ToList(),
                Docs.Where(d => Has(d.Doc.Title) || Has(d.FileName) || Has(d.Doc.TaskCard?.Title) || Has(PathText(d.Doc.FolderId)))
                    .OrderBy(d => d.Doc.Title, StringComparer.OrdinalIgnoreCase)
                    .ToList());
        }
    }

    /// <summary>
    /// The group's Docs: files kept for reference, in folders. Files added to a card arrive by themselves, in a folder for
    /// the card (inside its project's folder, with pictures in a "Pictures" folder of their own), and become approved when
    /// the card is approved as finished. Anyone can add files and folders too. Anyone can change or remove files that
    /// aren't approved; approved ones only supervisors can. Every change is kept as a new version.
    /// </summary>
    public class DocService
    {
        public const int MaxTitle = 200;
        public const int MaxFolderName = 200;
        public const int MaxFeedback = 2000;
        public const int MaxQuote = 1000;
        public const int MaxQuoteContext = 64;
        public const int MaxDrawing = 100_000;

        /// <summary>The colours to highlight and draw in (yellow first, the usual highlighter).</summary>
        public static readonly IReadOnlyList<string> FeedbackColors =
            ["#facc15", "#4ade80", "#38bdf8", "#f472b6", "#fb923c", "#a78bfa", "#ef4444", "#1f2937"];
        public const string PicturesFolderName = "Pictures";

        private readonly IApplicationDbContextFactory _dbFactory;

        public DocService(IApplicationDbContextFactory dbFactory)
        {
            _dbFactory = dbFactory;
        }

        /// <summary>Whether someone can change or remove a file: anyone if it isn't approved, otherwise supervisors.</summary>
        public static bool CanManage(Doc doc, bool isSupervisor) => isSupervisor || !doc.IsApproved;

        /// <summary>A folder's name: a project's or card's folder follows the project's or card's name.</summary>
        public static string FolderName(DocFolder folder) =>
            folder.IsPictures ? folder.Name : folder.TaskCard?.Title ?? folder.Project?.Name ?? folder.Name;

        /// <summary>Whether a folder can be renamed (project and card folders are named after them; Pictures is Pictures).</summary>
        public static bool CanRename(DocFolder folder) => !folder.IsPictures && folder.TaskCardId == null && folder.ProjectId == null;

        // ---------- reading ----------

        /// <summary>All of the group's folders and files.</summary>
        public async Task<DocLibrary> GetLibraryAsync(int groupId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<DocFolder> folders = await db.DocFolders.AsNoTracking()
                .Include(f => f.Project)
                .Include(f => f.TaskCard)
                .Where(f => f.GroupId == groupId)
                .ToListAsync();
            List<Doc> docs = await db.Docs.AsNoTracking()
                .Include(d => d.TaskCard)
                .Where(d => d.GroupId == groupId)
                .ToListAsync();
            var versions = (await db.DocVersions
                    .Where(v => v.Doc.GroupId == groupId)
                    .Select(v => new { v.Id, v.DocId, v.FileName, v.CreatedOn, v.CreatedByName })
                    .ToListAsync())
                .GroupBy(v => v.DocId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(v => v.Id).ToList());
            Dictionary<int, int> open = await db.DocFeedback
                .Where(f => f.Doc.GroupId == groupId && !f.IsDone)
                .GroupBy(f => f.DocId)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToDictionaryAsync(g => g.Key, g => g.Count);

            List<DocSummary> summaries = docs
                .Where(d => versions.ContainsKey(d.Id))
                .Select(d =>
                {
                    var latest = versions[d.Id][0];
                    return new DocSummary(d, versions[d.Id].Count, latest.Id, latest.FileName, latest.CreatedOn, latest.CreatedByName,
                        open.GetValueOrDefault(d.Id));
                })
                .ToList();
            return new DocLibrary(folders, summaries);
        }

        /// <summary>A file's versions, newest first (without what's in them).</summary>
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

        /// <summary>
        /// A version's file, for the viewer's private link (which has already checked who may see it). An HTML page gets
        /// the pictures it uses put into it, from the pictures next to it (in its folder or that folder's Pictures folder).
        /// </summary>
        public async Task<(byte[] Data, string FileName, string ContentType)?> GetVersionFileAsync(int versionId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            var file = await db.DocVersions.AsNoTracking()
                .Where(v => v.Id == versionId)
                .Select(v => new { v.Data, v.FileName, v.Doc.GroupId, v.Doc.FolderId })
                .FirstOrDefaultAsync();
            if (file == null)
            {
                return null;
            }
            string type = TaskService.FileType(file.FileName) ?? "application/octet-stream";
            if (type != "text/html")
            {
                return (file.Data, file.FileName, type);
            }

            // The newest version of each picture next to the page
            List<int> pictureFolders = file.FolderId is int folderId
                ? await db.DocFolders.Where(f => f.ParentId == folderId && f.IsPictures).Select(f => f.Id).ToListAsync()
                : [];
            var nearby = (await db.DocVersions
                    .Where(v => v.Doc.GroupId == file.GroupId &&
                                (v.Doc.FolderId == file.FolderId || (v.Doc.FolderId != null && pictureFolders.Contains(v.Doc.FolderId.Value))))
                    .Select(v => new { v.Id, v.DocId, v.FileName })
                    .ToListAsync())
                .GroupBy(v => v.DocId)
                .Select(g => g.MaxBy(v => v.Id))
                .Where(v => TaskService.FileType(v.FileName)?.StartsWith("image/") == true)
                .ToList();
            if (nearby.Count == 0)
            {
                return (file.Data, file.FileName, type);
            }

            byte[] page = await DocumentPictures.InlineAsync(file.Data, async path =>
            {
                string wanted = DocumentPictures.FileNameOf(path);
                var match = nearby.FirstOrDefault(p => string.Equals(p.FileName, wanted, StringComparison.OrdinalIgnoreCase))
                            ?? nearby.FirstOrDefault(p => DocumentPictures.SameBaseName(p.FileName, wanted));
                if (match == null)
                {
                    return null;
                }
                byte[] data = await db.DocVersions.Where(v => v.Id == match.Id).Select(v => v.Data).FirstAsync();
                return (data, TaskService.FileType(match.FileName));
            });
            return (page, file.FileName, type);
        }

        // ---------- files ----------

        /// <summary>
        /// Adds files straight to Docs (anyone can), into a folder (null: the top). Pictures that an HTML page chosen at the
        /// same time uses are put into the page instead of being added on their own. Not approved: they didn't come from a
        /// card a supervisor approved.
        /// </summary>
        /// <param name="replace">
        /// Names of files that should go in as a newer version of the file with the same name already in the folder.
        /// Any other file whose name is already taken there is added under a free name ("plan (2).pdf"), so nothing is
        /// ever added twice under one name.
        /// </param>
        public async Task<(Result Result, int Added, int Replaced)> AddFilesAsync(int groupId, int? folderId, IReadOnlyList<NewFile> files,
            IReadOnlyCollection<string> replace = null, bool isSupervisor = false)
        {
            files ??= [];
            if (files.Count == 0)
            {
                return (Result.Fail("Choose the files to add."), 0, 0);
            }
            foreach (NewFile file in files)
            {
                Result check = CheckFile(file);
                if (!check.Success)
                {
                    return (check, 0, 0);
                }
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            if (!await FolderInGroupAsync(db, groupId, folderId))
            {
                return (FolderNotFound, 0, 0);
            }

            List<(NewFile File, byte[] Data)> add = await ToAddAsync(files);
            List<(Doc Doc, string FileName)> here = await NamesInAsync(db, groupId, folderId);
            var replacing = new HashSet<string>(replace ?? [], StringComparer.OrdinalIgnoreCase);
            Doc SameName(string name) => here.FirstOrDefault(h => string.Equals(h.FileName, name, StringComparison.OrdinalIgnoreCase)).Doc;
            if (add.Any(a => replacing.Contains(a.File.Name) && SameName(a.File.Name) is Doc d && !CanManage(d, isSupervisor)))
            {
                return (OnlySupervisors, 0, 0);
            }

            var taken = new HashSet<string>(here.Select(h => h.FileName).Where(n => n != null), StringComparer.OrdinalIgnoreCase);
            int added = 0, replaced = 0;
            foreach (var (file, data) in add)
            {
                if (SameName(file.Name) is Doc same && replacing.Contains(file.Name))
                {
                    db.DocVersions.Add(new DocVersion { DocId = same.Id, Number = await NextNumberAsync(db, same.Id), FileName = file.Name, Data = data });
                    replaced++;
                    continue;
                }
                string name = TaskService.FreeName(file.Name, taken);
                taken.Add(name);
                db.Docs.Add(new Doc
                {
                    GroupId = groupId,
                    Title = TitleOrFromFile(null, name),
                    FolderId = folderId,
                    Versions = [new DocVersion { Number = 1, FileName = name, Data = data }]
                });
                added++;
            }
            await db.SaveChangesAsync();
            return (Result.Ok(), added, replaced);
        }

        /// <summary>A file chosen to add whose name is already taken in the folder, and whether this person may replace that one.</summary>
        public record NameClash(string FileName, bool CanReplace);

        /// <summary>
        /// Which of the files chosen to add have the same name as one already in the folder (pictures that go inside a page
        /// chosen with them don't count), and every name taken there, so a new name can be checked.
        /// </summary>
        public async Task<(List<NameClash> Clashes, List<string> Taken)> FindClashesAsync(int groupId, int? folderId, IReadOnlyList<NewFile> files, bool isSupervisor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<(Doc Doc, string FileName)> here = await NamesInAsync(db, groupId, folderId);
            var clashes = new List<NameClash>();
            foreach (var (file, _) in await ToAddAsync(files ?? []))
            {
                Doc same = here.FirstOrDefault(h => string.Equals(h.FileName, file.Name, StringComparison.OrdinalIgnoreCase)).Doc;
                if (same != null)
                {
                    clashes.Add(new NameClash(file.Name, CanManage(same, isSupervisor)));
                }
            }
            return (clashes, here.Select(h => h.FileName).Where(n => n != null).ToList());
        }

        // The files that will actually be added: each page with the pictures it uses put inside it, then everything else
        private async Task<List<(NewFile File, byte[] Data)>> ToAddAsync(IReadOnlyList<NewFile> files)
        {
            List<NewFile> pictures = files.Where(f => IsPicture(f.Name)).ToList();
            var used = new HashSet<NewFile>();
            var add = new List<(NewFile File, byte[] Data)>();
            foreach (NewFile page in files.Where(f => IsPage(f.Name)))
            {
                add.Add((page, await WithPicturesAsync(page, pictures, used)));
            }
            add.AddRange(files.Where(f => !IsPage(f.Name) && !used.Contains(f)).Select(f => (f, f.Data)));
            return add;
        }

        // The files straight inside a folder, each with the name of its newest version
        private static async Task<List<(Doc Doc, string FileName)>> NamesInAsync(IApplicationDbContext db, int groupId, int? folderId)
        {
            var rows = await db.Docs
                .Where(d => d.GroupId == groupId && d.FolderId == folderId)
                .Select(d => new { Doc = d, FileName = d.Versions.OrderByDescending(v => v.Number).Select(v => v.FileName).FirstOrDefault() })
                .ToListAsync();
            return rows.Select(r => (r.Doc, r.FileName)).ToList();
        }

        /// <summary>Uploads a new version of a file (anyone for files that aren't approved, otherwise supervisors).</summary>
        public async Task<Result> AddVersionAsync(int groupId, int docId, NewFile file, IReadOnlyList<NewFile> pictures, bool isSupervisor)
        {
            Result check = CheckFile(file);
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

            byte[] data = IsPage(file.Name) ? await WithPicturesAsync(file, pictures ?? [], []) : file.Data;
            db.DocVersions.Add(new DocVersion { DocId = docId, Number = await NextNumberAsync(db, docId), FileName = file.Name, Data = data });
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Renames a file or moves it to another folder (null: the top of Docs).</summary>
        public async Task<Result> UpdateAsync(int groupId, int docId, string title, int? folderId, bool isSupervisor)
        {
            title = title?.Trim() ?? "";
            if (title.Length == 0)
            {
                return Result.Fail("Give the file a title.");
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
            if (!await FolderInGroupAsync(db, groupId, folderId))
            {
                return FolderNotFound;
            }

            doc.Title = title;
            doc.FolderId = folderId;
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Removes a file and all its versions (the card it came from, if any, keeps its own copy).</summary>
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

            await db.DocFeedback.Where(f => f.DocId == docId).ExecuteDeleteAsync();
            await db.DocVersions.Where(v => v.DocId == docId).ExecuteDeleteAsync();
            db.Docs.Remove(doc);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>What deleting several things at once did, and what it had to leave.</summary>
        public record DeleteManyOutcome(int Files, int Folders, int ApprovedLeft, int FullFoldersLeft);

        /// <summary>
        /// Deletes the chosen files and folders together. Folders go only once they're empty (after the chosen files in them
        /// are gone); approved files only for supervisors. What can't go is left, and counted.
        /// </summary>
        public async Task<DeleteManyOutcome> DeleteManyAsync(int groupId, IReadOnlyCollection<int> docIds, IReadOnlyCollection<int> folderIds, bool isSupervisor)
        {
            docIds ??= [];
            folderIds ??= [];
            await using IApplicationDbContext db = _dbFactory.Create();

            List<Doc> docs = await db.Docs.Where(d => d.GroupId == groupId && docIds.Contains(d.Id)).ToListAsync();
            List<int> goes = docs.Where(d => CanManage(d, isSupervisor)).Select(d => d.Id).ToList();
            await db.DocFeedback.Where(f => goes.Contains(f.DocId)).ExecuteDeleteAsync();
            await db.DocVersions.Where(v => goes.Contains(v.DocId)).ExecuteDeleteAsync();
            await db.Docs.Where(d => goes.Contains(d.Id)).ExecuteDeleteAsync();

            // Inner folders first, so a chosen folder that only held other chosen folders goes too
            var left = new HashSet<int>(await db.DocFolders.Where(f => f.GroupId == groupId && folderIds.Contains(f.Id)).Select(f => f.Id).ToListAsync());
            int folders = 0;
            for (int gone = -1; gone != 0 && left.Count > 0;)
            {
                List<int> empty = await db.DocFolders
                    .Where(f => left.Contains(f.Id) && !db.Docs.Any(d => d.FolderId == f.Id) && !db.DocFolders.Any(c => c.ParentId == f.Id))
                    .Select(f => f.Id)
                    .ToListAsync();
                gone = await db.DocFolders.Where(f => empty.Contains(f.Id)).ExecuteDeleteAsync();
                folders += gone;
                left.ExceptWith(empty);
            }
            return new DeleteManyOutcome(goes.Count, folders, docs.Count - goes.Count, left.Count);
        }

        // ---------- folders ----------

        /// <summary>Makes a folder (anyone can), inside another one or at the top of Docs.</summary>
        public async Task<(Result Result, int FolderId)> CreateFolderAsync(int groupId, string name, int? parentId)
        {
            Result check = CheckFolderName(ref name);
            if (!check.Success)
            {
                return (check, 0);
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            if (!await FolderInGroupAsync(db, groupId, parentId))
            {
                return (FolderNotFound, 0);
            }
            if (await NameTakenAsync(db, groupId, parentId, name, null))
            {
                return (Result.Fail($"There's already a folder called “{name}” here."), 0);
            }

            var folder = new DocFolder { GroupId = groupId, Name = name, ParentId = parentId };
            db.DocFolders.Add(folder);
            await db.SaveChangesAsync();
            return (Result.Ok(), folder.Id);
        }

        /// <summary>Renames a folder someone made (project and card folders follow the project's or card's name).</summary>
        public async Task<Result> RenameFolderAsync(int groupId, int folderId, string name)
        {
            Result check = CheckFolderName(ref name);
            if (!check.Success)
            {
                return check;
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            DocFolder folder = await db.DocFolders.FirstOrDefaultAsync(f => f.Id == folderId && f.GroupId == groupId);
            if (folder == null)
            {
                return FolderNotFound;
            }
            if (!CanRename(folder))
            {
                return Result.Fail(folder.IsPictures
                    ? "The Pictures folder keeps its name."
                    : "This folder is named after its project or card. Rename that instead.");
            }
            if (await NameTakenAsync(db, groupId, folder.ParentId, name, folderId))
            {
                return Result.Fail($"There's already a folder called “{name}” here.");
            }

            folder.Name = name;
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Moves a folder (and everything in it) into another folder, or to the top of Docs.</summary>
        public async Task<Result> MoveFolderAsync(int groupId, int folderId, int? parentId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            DocFolder folder = await db.DocFolders.FirstOrDefaultAsync(f => f.Id == folderId && f.GroupId == groupId);
            if (folder == null)
            {
                return FolderNotFound;
            }
            if (folder.IsPictures)
            {
                return Result.Fail("The Pictures folder stays with its card's folder.");
            }
            if (!await FolderInGroupAsync(db, groupId, parentId))
            {
                return FolderNotFound;
            }
            // Not into itself, or into a folder inside it
            for (int? id = parentId; id is int at; id = await db.DocFolders.Where(f => f.Id == at).Select(f => f.ParentId).FirstOrDefaultAsync())
            {
                if (at == folderId)
                {
                    return Result.Fail("A folder can't go inside itself.");
                }
            }

            folder.ParentId = parentId;
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Deletes a folder, once it's empty.</summary>
        public async Task<Result> DeleteFolderAsync(int groupId, int folderId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            DocFolder folder = await db.DocFolders.FirstOrDefaultAsync(f => f.Id == folderId && f.GroupId == groupId);
            if (folder == null)
            {
                return Result.Ok(); // already gone
            }
            if (await db.Docs.AnyAsync(d => d.FolderId == folderId) || await db.DocFolders.AnyAsync(f => f.ParentId == folderId))
            {
                return Result.Fail("Only empty folders can be deleted. Move or remove what's in it first.");
            }

            db.DocFolders.Remove(folder);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        // ---------- feedback ----------

        /// <summary>A file's feedback, newest first: open and done (the done ones are its history).</summary>
        public async Task<List<DocFeedback>> GetFeedbackAsync(int groupId, int docId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            return await db.DocFeedback.AsNoTracking()
                .Where(f => f.DocId == docId && f.Doc.GroupId == groupId)
                .OrderByDescending(f => f.Id)
                .ToListAsync();
        }

        /// <summary>The file in Docs that a card's file was copied into, and its newest version's number (null if it's not in Docs).</summary>
        public async Task<(int DocId, int VersionNumber)?> FindForCardFileAsync(int groupId, int attachmentId)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            var found = await db.DocVersions
                .Where(v => v.TaskAttachmentId == attachmentId && v.Doc.GroupId == groupId)
                .OrderByDescending(v => v.Id)
                .Select(v => new { v.DocId, Latest = v.Doc.Versions.Max(x => x.Number) })
                .FirstOrDefaultAsync();
            return found == null ? null : (found.DocId, found.Latest);
        }

        /// <summary>
        /// Adds feedback (anyone in the group can): on the whole file, or on the highlighted words (<paramref name="quote"/>,
        /// with a little of the text either side).
        /// </summary>
        public async Task<(Result Result, int FeedbackId)> AddFeedbackAsync(int groupId, int docId, int versionNumber, string text,
            string quote = null, string quotePrefix = null, string quoteSuffix = null, string color = null, string drawing = null)
        {
            if (color != null && !FeedbackColors.Contains(color))
            {
                return (Result.Fail("Pick one of the colours."), 0);
            }
            drawing = string.IsNullOrWhiteSpace(drawing) ? null : drawing;
            if (drawing != null && (drawing.Length > MaxDrawing || !IsDrawing(drawing)))
            {
                return (Result.Fail("That drawing is too big to keep. Try fewer or shorter lines."), 0);
            }
            text = text?.Trim() ?? "";
            if (text.Length == 0)
            {
                return (Result.Fail("Write your feedback first."), 0);
            }
            if (text.Length > MaxFeedback)
            {
                return (Result.Fail($"Keep feedback under {MaxFeedback} characters."), 0);
            }
            quote = string.IsNullOrWhiteSpace(quote) ? null : Clip(quote, MaxQuote);

            await using IApplicationDbContext db = _dbFactory.Create();
            if (!await db.Docs.AnyAsync(d => d.Id == docId && d.GroupId == groupId))
            {
                return (NotFound, 0);
            }

            var feedback = new DocFeedback
            {
                DocId = docId,
                VersionNumber = versionNumber,
                Text = text,
                Quote = quote,
                QuotePrefix = quote == null ? null : ClipEnd(quotePrefix ?? "", MaxQuoteContext),
                QuoteSuffix = quote == null ? null : Clip(quoteSuffix ?? "", MaxQuoteContext),
                Color = color,
                Drawing = drawing
            };
            db.DocFeedback.Add(feedback);
            await db.SaveChangesAsync();
            return (Result.Ok(), feedback.Id);
        }

        /// <summary>Ticks feedback off as done, or reopens it (anyone in the group can; who did it is kept).</summary>
        public async Task<Result> SetFeedbackDoneAsync(int groupId, int feedbackId, bool done, TaskActor actor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            DocFeedback feedback = await db.DocFeedback.FirstOrDefaultAsync(f => f.Id == feedbackId && f.Doc.GroupId == groupId);
            if (feedback == null)
            {
                return FeedbackNotFound;
            }
            if (feedback.IsDone != done)
            {
                feedback.IsDone = done;
                feedback.DoneOn = done ? actor.Now : null;
                feedback.DoneById = done ? actor.UserId : null;
                feedback.DoneByName = done ? Clip(actor.Name ?? "", 256) : null;
                await db.SaveChangesAsync();
            }
            return Result.Ok();
        }

        /// <summary>Changes the wording of feedback (only whoever wrote it).</summary>
        public async Task<Result> EditFeedbackAsync(int groupId, int feedbackId, string text, TaskActor actor)
        {
            text = text?.Trim() ?? "";
            if (text.Length == 0)
            {
                return Result.Fail("Feedback can't be empty. Delete it instead.");
            }
            if (text.Length > MaxFeedback)
            {
                return Result.Fail($"Keep feedback under {MaxFeedback} characters.");
            }

            await using IApplicationDbContext db = _dbFactory.Create();
            DocFeedback feedback = await db.DocFeedback.FirstOrDefaultAsync(f => f.Id == feedbackId && f.Doc.GroupId == groupId);
            if (feedback == null)
            {
                return FeedbackNotFound;
            }
            if (feedback.CreatedById != actor.UserId)
            {
                return Result.Fail("Only whoever wrote it can change it.");
            }
            feedback.Text = text;
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Deletes feedback given by mistake (whoever wrote it, or a supervisor). It's gone from the history too.</summary>
        public async Task<Result> DeleteFeedbackAsync(int groupId, int feedbackId, TaskActor actor)
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            DocFeedback feedback = await db.DocFeedback.FirstOrDefaultAsync(f => f.Id == feedbackId && f.Doc.GroupId == groupId);
            if (feedback == null)
            {
                return Result.Ok(); // already gone
            }
            if (!actor.IsSupervisor && feedback.CreatedById != actor.UserId)
            {
                return Result.Fail("Only whoever wrote it, or a supervisor, can delete it.");
            }
            db.DocFeedback.Remove(feedback);
            await db.SaveChangesAsync();
            return Result.Ok();
        }

        /// <summary>Whether some JSON is a drawing: an object with the page width and a list of strokes.</summary>
        private static bool IsDrawing(string json)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json);
                var root = doc.RootElement;
                return root.ValueKind == System.Text.Json.JsonValueKind.Object
                    && root.TryGetProperty("w", out var w) && w.ValueKind == System.Text.Json.JsonValueKind.Number
                    && root.TryGetProperty("strokes", out var strokes) && strokes.ValueKind == System.Text.Json.JsonValueKind.Array
                    && strokes.GetArrayLength() > 0;
            }
            catch (System.Text.Json.JsonException)
            {
                return false;
            }
        }

        private static readonly Result FeedbackNotFound = Result.Fail("That feedback could not be found. It may have been deleted.");

        private static string ClipEnd(string s, int max) => s.Length <= max ? s : s[^max..];

        // ---------- from cards (called by TaskService, with the card's database work) ----------

        /// <summary>
        /// Copies files just added to a card into Docs: a new version of the card's file with the same name, or a new file
        /// in the card's folder (pictures in its Pictures folder). The files must already be saved (they need their
        /// numbers). Not approved until the card is. Saved by the caller.
        /// </summary>
        public static async Task CardFilesAddedAsync(IApplicationDbContext db, TaskCard card, IEnumerable<TaskAttachment> files)
        {
            List<Doc> cardDocs = await db.Docs.Where(d => d.TaskCardId == card.Id).ToListAsync();
            var next = new Dictionary<Doc, int>();
            foreach (TaskAttachment file in files.Where(f => f.Data != null && f.Url == null))
            {
                Doc doc = cardDocs.FirstOrDefault(d => string.Equals(d.SourceFileName, file.Name, StringComparison.OrdinalIgnoreCase));
                if (doc == null)
                {
                    DocFolder folder = await CardFolderAsync(db, card);
                    doc = new Doc
                    {
                        GroupId = card.GroupId,
                        Title = TitleOrFromFile(null, file.Name),
                        Folder = IsPicture(file.Name) ? await PicturesFolderAsync(db, card, folder) : folder,
                        TaskCardId = card.Id,
                        SourceFileName = file.Name
                    };
                    db.Docs.Add(doc);
                    cardDocs.Add(doc);
                    next[doc] = 1;
                }
                else if (!next.ContainsKey(doc))
                {
                    next[doc] = await NextNumberAsync(db, doc.Id);
                }

                // A newer version: not reviewed until the card is approved again
                doc.IsApproved = false;
                doc.Versions.Add(new DocVersion { Number = next[doc]++, FileName = file.Name, Data = file.Data, TaskAttachmentId = file.Id });
            }
        }

        /// <summary>
        /// A card file was replaced with a newer one: it becomes a new version of the same file in Docs (which takes the
        /// new name if it changed). The file must already be saved. Saved by the caller.
        /// </summary>
        public static async Task CardFileReplacedAsync(IApplicationDbContext db, TaskCard card, TaskAttachment file, string oldName)
        {
            Doc doc = await db.Docs.FirstOrDefaultAsync(d => d.TaskCardId == card.Id && d.SourceFileName == oldName)
                      ?? await db.Docs.FirstOrDefaultAsync(d => d.TaskCardId == card.Id && d.Versions.Any(v => v.TaskAttachmentId == file.Id));
            if (doc == null)
            {
                await CardFilesAddedAsync(db, card, [file]);
                return;
            }
            doc.SourceFileName = file.Name;
            doc.IsApproved = false;
            db.DocVersions.Add(new DocVersion
            {
                DocId = doc.Id, Number = await NextNumberAsync(db, doc.Id), FileName = file.Name, Data = file.Data, TaskAttachmentId = file.Id
            });
        }

        /// <summary>
        /// A supervisor approved the card as finished: any of its files not yet in Docs are copied there, and its files in
        /// Docs become approved (their newest versions marked as the approved ones). Saves.
        /// </summary>
        public static async Task CardApprovedAsync(IApplicationDbContext db, TaskCard card)
        {
            List<TaskAttachment> missing = await db.TaskAttachments
                .Where(a => a.TaskCardId == card.Id && a.Data != null && !db.DocVersions.Any(v => v.TaskAttachmentId == a.Id))
                .OrderBy(a => a.Id)
                .ToListAsync();
            if (missing.Count > 0)
            {
                await CardFilesAddedAsync(db, card, missing);
                await db.SaveChangesAsync();
            }
            await MarkApprovedAsync(db, card.Id);
        }

        /// <summary>A card's files in Docs become approved, their newest versions marked as the approved ones.</summary>
        private static async Task MarkApprovedAsync(IApplicationDbContext db, int cardId)
        {
            await db.Docs.Where(d => d.TaskCardId == cardId).ExecuteUpdateAsync(s => s.SetProperty(d => d.IsApproved, true));
            await db.DocVersions
                .Where(v => v.Doc.TaskCardId == cardId && !db.DocVersions.Any(o => o.DocId == v.DocId && o.Id > v.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(v => v.FromApprovedCard, true));
        }

        /// <summary>
        /// Run once, when Docs got folders: copies the files that were already on cards into Docs, in their card's folder
        /// (approved if the card is finished), and moves card documents from before folders into their card's folder.
        /// A document already copied when its card was approved is matched up with its card file, not copied again.
        /// Returns how many files were copied.
        /// </summary>
        public async Task<int> CopyExistingCardFilesAsync()
        {
            await using IApplicationDbContext db = _dbFactory.Create();
            List<int> cardIds = await db.TaskCards
                .Where(t => db.TaskAttachments.Any(a => a.TaskCardId == t.Id && a.Data != null) || db.Docs.Any(d => d.TaskCardId == t.Id))
                .OrderBy(t => t.Id)
                .Select(t => t.Id)
                .ToListAsync();

            int copied = 0;
            foreach (int cardId in cardIds)
            {
                TaskCard card = await db.TaskCards.FirstAsync(t => t.Id == cardId);

                // Card documents from before folders: into the card's folder
                foreach (Doc doc in await db.Docs.Where(d => d.TaskCardId == cardId && d.FolderId == null).ToListAsync())
                {
                    DocFolder folder = await CardFolderAsync(db, card);
                    doc.Folder = IsPicture(doc.SourceFileName) ? await PicturesFolderAsync(db, card, folder) : folder;
                }

                List<TaskAttachment> missing = await db.TaskAttachments
                    .Where(a => a.TaskCardId == cardId && a.Data != null && a.Url == null && !db.DocVersions.Any(v => v.TaskAttachmentId == a.Id))
                    .OrderBy(a => a.Id)
                    .ToListAsync();
                var toCopy = new List<TaskAttachment>();
                foreach (TaskAttachment file in missing)
                {
                    // Already copied when the card was approved before (that copy doesn't know its card file yet)
                    DocVersion earlier = (await db.DocVersions
                            .Where(v => v.Doc.TaskCardId == cardId && v.Doc.SourceFileName == file.Name && v.TaskAttachmentId == null)
                            .OrderByDescending(v => v.Id)
                            .ToListAsync())
                        .FirstOrDefault(v => v.TaskAttachmentId == null);
                    if (earlier != null)
                    {
                        earlier.TaskAttachmentId = file.Id;
                    }
                    else
                    {
                        toCopy.Add(file);
                    }
                }
                await CardFilesAddedAsync(db, card, toCopy);
                await db.SaveChangesAsync();
                copied += toCopy.Count;

                // The copies show who added each file to the card, and when (not the moment they were copied)
                List<int?> copiedIds = toCopy.Select(f => (int?)f.Id).ToList();
                await db.DocVersions
                    .Where(v => copiedIds.Contains(v.TaskAttachmentId))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(v => v.CreatedOn, v => db.TaskAttachments.Where(a => a.Id == v.TaskAttachmentId).Select(a => a.CreatedOn).First())
                        .SetProperty(v => v.CreatedById, v => db.TaskAttachments.Where(a => a.Id == v.TaskAttachmentId).Select(a => a.CreatedById).First())
                        .SetProperty(v => v.CreatedByName, v => db.TaskAttachments.Where(a => a.Id == v.TaskAttachmentId).Select(a => a.CreatedByName).First()));

                if (card.Column == Schedule.Core.Entities.Enums.TaskColumn.Done)
                {
                    await MarkApprovedAsync(db, cardId);
                }
            }
            return copied;
        }

        /// <summary>
        /// Card files were removed: their copies in Docs go too, unless approved (those stay until a supervisor removes them).
        /// Card folders left empty go as well. Saved by the caller.
        /// </summary>
        public static async Task CardFilesRemovedAsync(IApplicationDbContext db, IReadOnlyCollection<int> attachmentIds)
        {
            if (attachmentIds.Count == 0)
            {
                return;
            }
            List<int?> ids = attachmentIds.Select(id => (int?)id).ToList();
            List<int> docIds = await db.DocVersions
                .Where(v => ids.Contains(v.TaskAttachmentId) && !v.Doc.IsApproved)
                .Select(v => v.DocId)
                .Distinct()
                .ToListAsync();
            if (docIds.Count == 0)
            {
                return;
            }

            await db.DocVersions.Where(v => ids.Contains(v.TaskAttachmentId) && docIds.Contains(v.DocId)).ExecuteDeleteAsync();
            // Files with nothing left in them go
            IQueryable<Doc> empty = db.Docs.Where(d => docIds.Contains(d.Id) && !db.DocVersions.Any(v => v.DocId == d.Id));
            List<int> folders = await empty.Where(d => d.FolderId != null).Select(d => d.FolderId.Value).Distinct().ToListAsync();
            await db.DocFeedback.Where(f => empty.Any(d => d.Id == f.DocId)).ExecuteDeleteAsync();
            await empty.ExecuteDeleteAsync();
            await TidyAsync(db, folders);
        }

        /// <summary>
        /// A card is being deleted: its files in Docs go too, unless approved (those stay, no longer pointing at the card).
        /// Its folders go if they're empty; otherwise they keep the card's name. Saved by the caller.
        /// </summary>
        public static async Task CardRemovedAsync(IApplicationDbContext db, TaskCard card)
        {
            await db.DocFeedback.Where(f => f.Doc.TaskCardId == card.Id && !f.Doc.IsApproved).ExecuteDeleteAsync();
            await db.DocVersions.Where(v => v.Doc.TaskCardId == card.Id && !v.Doc.IsApproved).ExecuteDeleteAsync();
            await db.Docs.Where(d => d.TaskCardId == card.Id && !d.IsApproved).ExecuteDeleteAsync();
            await db.Docs.Where(d => d.TaskCardId == card.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.TaskCardId, (int?)null));

            List<DocFolder> folders = await db.DocFolders.Where(f => f.TaskCardId == card.Id).ToListAsync();
            await TidyAsync(db, folders.OrderByDescending(f => f.IsPictures).Select(f => f.Id).ToList());
            foreach (DocFolder folder in folders.Where(f => db.DocFolders.Local.Contains(f)))
            {
                folder.TaskCardId = null;
                if (!folder.IsPictures)
                {
                    folder.Name = Clip(card.Title, MaxFolderName);
                }
            }
        }

        /// <summary>
        /// A card moved to another project (or out of one): its folder moves with it, unless someone put it somewhere else.
        /// Saves.
        /// </summary>
        public static async Task CardProjectChangedAsync(IApplicationDbContext db, TaskCard card, int? oldProjectId)
        {
            DocFolder folder = await db.DocFolders.FirstOrDefaultAsync(f => f.TaskCardId == card.Id && !f.IsPictures);
            if (folder == null)
            {
                return;
            }
            DocFolder oldParent = folder.ParentId is int parentId ? await db.DocFolders.FirstOrDefaultAsync(f => f.Id == parentId) : null;
            if (oldParent != null && (oldParent.ProjectId == null || oldParent.ProjectId != oldProjectId))
            {
                return; // someone filed it in a folder of their own: leave it there
            }

            if (card.ProjectId is int projectId)
            {
                folder.Parent = await ProjectFolderAsync(db, card.GroupId, projectId);
            }
            else
            {
                folder.Parent = null;
                folder.ParentId = null;
            }
            await db.SaveChangesAsync();
            if (oldParent != null)
            {
                await TidyAsync(db, [oldParent.Id]);
                await db.SaveChangesAsync();
            }
        }

        /// <summary>A project is being deleted: its folder stays (with the project's name), as an ordinary folder. Saved by the caller.</summary>
        public static async Task ProjectRemovedAsync(IApplicationDbContext db, TaskProject project)
        {
            foreach (DocFolder folder in await db.DocFolders.Where(f => f.ProjectId == project.Id).ToListAsync())
            {
                if (db.DocFolders.Local.Contains(folder))
                {
                    folder.ProjectId = null;
                    folder.Name = Clip(project.Name, MaxFolderName);
                }
            }
        }

        // ---------- helpers ----------

        private static readonly Result NotFound = Result.Fail("That file could not be found. It may have been removed.");
        private static readonly Result FolderNotFound = Result.Fail("That folder could not be found. It may have been deleted.");
        private static readonly Result OnlySupervisors = Result.Fail("This file was approved, so only a supervisor can change or remove it.");

        private static bool IsPage(string name) => TaskService.FileType(name) == "text/html";

        private static bool IsPicture(string name) => TaskService.FileType(name)?.StartsWith("image/") == true;

        private static Result CheckFile(NewFile file)
        {
            if (file?.Data == null || file.Data.Length == 0)
            {
                return Result.Fail("Choose a file to add.");
            }
            if (TaskService.FileType(file.Name) == null)
            {
                return Result.Fail($"“{file.Name}” can't be added. Pictures, HTML documents, PDFs, Office files, text and zip files can.");
            }
            if (file.Data.Length > TaskService.MaxFileBytes)
            {
                return Result.Fail($"“{file.Name}” is too big. Files can be up to {TaskService.MaxFileBytes / 1_000_000} MB.");
            }
            return Result.Ok();
        }

        private static Result CheckFolderName(ref string name)
        {
            name = name?.Trim() ?? "";
            if (name.Length == 0)
            {
                return Result.Fail("Give the folder a name.");
            }
            if (name.Length > MaxFolderName)
            {
                return Result.Fail($"Keep the folder name under {MaxFolderName} characters.");
            }
            return Result.Ok();
        }

        private static async Task<bool> NameTakenAsync(IApplicationDbContext db, int groupId, int? parentId, string name, int? except) =>
            (await db.DocFolders
                .Where(f => f.GroupId == groupId && f.ParentId == parentId && f.Id != except && f.TaskCardId == null && f.ProjectId == null)
                .Select(f => f.Name)
                .ToListAsync())
            .Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

        private static async Task<bool> FolderInGroupAsync(IApplicationDbContext db, int groupId, int? folderId) =>
            folderId is not int id || await db.DocFolders.AnyAsync(f => f.Id == id && f.GroupId == groupId);

        private static async Task<int> NextNumberAsync(IApplicationDbContext db, int docId) =>
            (await db.DocVersions.Where(v => v.DocId == docId).MaxAsync(v => (int?)v.Number) ?? 0) + 1;

        /// <summary>The card's folder in Docs, made (inside its project's folder) if it hasn't got one yet.</summary>
        private static async Task<DocFolder> CardFolderAsync(IApplicationDbContext db, TaskCard card)
        {
            DocFolder folder = db.DocFolders.Local.FirstOrDefault(f => f.TaskCardId == card.Id && !f.IsPictures)
                               ?? await db.DocFolders.FirstOrDefaultAsync(f => f.TaskCardId == card.Id && !f.IsPictures);
            if (folder == null)
            {
                folder = new DocFolder
                {
                    GroupId = card.GroupId,
                    Name = Clip(card.Title ?? "Card", MaxFolderName),
                    TaskCardId = card.Id,
                    Parent = card.ProjectId is int projectId ? await ProjectFolderAsync(db, card.GroupId, projectId) : null
                };
                db.DocFolders.Add(folder);
            }
            return folder;
        }

        /// <summary>The Pictures folder inside a card's folder, made if it isn't there yet.</summary>
        private static async Task<DocFolder> PicturesFolderAsync(IApplicationDbContext db, TaskCard card, DocFolder cardFolder)
        {
            DocFolder folder = db.DocFolders.Local.FirstOrDefault(f => f.TaskCardId == card.Id && f.IsPictures)
                               ?? await db.DocFolders.FirstOrDefaultAsync(f => f.TaskCardId == card.Id && f.IsPictures);
            if (folder == null)
            {
                folder = new DocFolder { GroupId = card.GroupId, Name = PicturesFolderName, TaskCardId = card.Id, IsPictures = true, Parent = cardFolder };
                db.DocFolders.Add(folder);
            }
            return folder;
        }

        /// <summary>A project's folder in Docs, made if it hasn't got one yet.</summary>
        private static async Task<DocFolder> ProjectFolderAsync(IApplicationDbContext db, int groupId, int projectId)
        {
            DocFolder folder = db.DocFolders.Local.FirstOrDefault(f => f.ProjectId == projectId && f.TaskCardId == null)
                               ?? await db.DocFolders.FirstOrDefaultAsync(f => f.ProjectId == projectId && f.TaskCardId == null);
            if (folder == null)
            {
                string name = await db.TaskProjects.Where(p => p.Id == projectId).Select(p => p.Name).FirstOrDefaultAsync() ?? "Project";
                folder = new DocFolder { GroupId = groupId, Name = Clip(name, MaxFolderName), ProjectId = projectId };
                db.DocFolders.Add(folder);
            }
            return folder;
        }

        /// <summary>
        /// Deletes folders the app made (for a card, its pictures, or a project) that are now empty, and then their
        /// folders above if those are left empty too. Folders people made are left alone. Files must already be gone
        /// from the database. Saved by the caller.
        /// </summary>
        private static async Task TidyAsync(IApplicationDbContext db, IEnumerable<int> folderIds)
        {
            var removed = new List<int>();
            var queue = new Queue<int>(folderIds.Distinct());
            while (queue.Count > 0)
            {
                int id = queue.Dequeue();
                DocFolder folder = await db.DocFolders.FirstOrDefaultAsync(f => f.Id == id);
                bool madeByApp = folder != null && (folder.TaskCardId != null || folder.ProjectId != null || folder.IsPictures);
                if (!madeByApp || removed.Contains(id) ||
                    await db.Docs.AnyAsync(d => d.FolderId == id) ||
                    await db.DocFolders.AnyAsync(f => f.ParentId == id && !removed.Contains(f.Id)))
                {
                    continue;
                }
                db.DocFolders.Remove(folder);
                removed.Add(id);
                if (folder.ParentId is int parentId)
                {
                    queue.Enqueue(parentId);
                }
            }
        }

        /// <summary>The page with the pictures it uses put in (matched by file name, like on a card); notes which were used.</summary>
        private static async Task<byte[]> WithPicturesAsync(NewFile page, IReadOnlyList<NewFile> pictures, HashSet<NewFile> used)
        {
            List<NewFile> images = pictures.Where(p => IsPicture(p.Name)).ToList();
            if (images.Count == 0)
            {
                return page.Data;
            }
            return await DocumentPictures.InlineAsync(page.Data, path =>
            {
                string wanted = DocumentPictures.FileNameOf(path);
                NewFile match = images.FirstOrDefault(p => string.Equals(p.Name, wanted, StringComparison.OrdinalIgnoreCase))
                                ?? images.FirstOrDefault(p => DocumentPictures.SameBaseName(p.Name, wanted));
                if (match != null)
                {
                    used.Add(match);
                }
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
            return name.Length == 0 ? "Untitled" : Clip(name, MaxTitle);
        }

        private static string Clip(string s, int max) => s.Length <= max ? s : s[..max];
    }
}
