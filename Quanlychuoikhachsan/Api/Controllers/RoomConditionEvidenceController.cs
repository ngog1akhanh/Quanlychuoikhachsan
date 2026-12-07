using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Quanlychuoikhachsan.Application.Common;
using Quanlychuoikhachsan.Application.Rooms;
using Quanlychuoikhachsan.Infrastructure.Authentication;

namespace Quanlychuoikhachsan.Api.Controllers;

/// <summary>Form multipart: các file ảnh minh chứng, tên trường "files".</summary>
public sealed class EvidenceUploadForm
{
    public List<IFormFile> Files { get; set; } = [];
}

/// <summary>
/// B4: ảnh minh chứng sự cố / hư hỏng chọn từ máy (App quản lý). Ảnh lưu trong thư mục riêng của API
/// (appsettings "Evidence:Folder", mặc định App_Data/evidence), KHÔNG để ở web khách vì là ảnh nội bộ.
/// Trường anh_minh_chung lưu danh sách đường dẫn "evidence/{tên file}" ngăn cách bằng dấu ";".
/// </summary>
[ApiController, Authorize, Route("v1/room-conditions/evidence")]
public sealed class RoomConditionEvidenceController(IConfiguration configuration, IWebHostEnvironment env) : ControllerBase
{
    private const int MaxFiles = 5;
    private const int MaxBytes = 5 * 1024 * 1024;
    public const string UrlPrefix = "evidence/";

    private string Folder
    {
        get
        {
            var folder = configuration["Evidence:Folder"] ?? "App_Data/evidence";
            return Path.GetFullPath(Path.IsPathRooted(folder) ? folder : Path.Combine(env.ContentRootPath, folder));
        }
    }

    /// <summary>POST /v1/room-conditions/evidence:upload → danh sách đường dẫn đã lưu (gán vào trường evidence khi ghi nhận / sửa sự cố).</summary>
    [HttpPost("~/v1/room-conditions/evidence:upload"), RequirePermission("HOUSEKEEPING_WRITE")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(30 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 30 * 1024 * 1024)]
    public async Task<ActionResult<IReadOnlyList<string>>> Upload([FromForm] EvidenceUploadForm form, CancellationToken ct)
    {
        var files = form.Files.Where(f => f.Length > 0).ToList();
        if (files.Count == 0) throw new InvalidArgumentException("Chưa chọn ảnh nào.");
        if (files.Count > MaxFiles) throw new InvalidArgumentException($"Mỗi lần tối đa {MaxFiles} ảnh minh chứng.");
        var contents = new List<(byte[] Bytes, string Extension)>();
        foreach (var file in files)
        {
            if (file.Length > MaxBytes) throw new InvalidArgumentException($"\"{file.FileName}\" vượt quá 5 MB.");
            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();
            var extension = RoomPhotoStorage.DetectExtension(bytes)
                ?? throw new InvalidArgumentException($"\"{file.FileName}\" không phải ảnh JPG, PNG hoặc WEBP.");
            contents.Add((bytes, extension));
        }
        Directory.CreateDirectory(Folder);
        var urls = new List<string>();
        foreach (var (bytes, extension) in contents)
        {
            var name = $"sc-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..34] + extension;
            await using (var stream = new FileStream(Path.Combine(Folder, name), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await stream.WriteAsync(bytes, ct);
            urls.Add(UrlPrefix + name);
        }
        return Ok(urls);
    }

    /// <summary>GET /v1/room-conditions/evidence/{tên file}: tải ảnh minh chứng để xem trong App.</summary>
    [HttpGet("{name}"), RequirePermission("HOUSEKEEPING_READ")]
    public IActionResult Download(string name)
    {
        var safe = Path.GetFileName(name);
        var path = Path.GetFullPath(Path.Combine(Folder, safe));
        if (safe.Length == 0 || !path.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(path))
            throw new ResourceNotFoundException("Không tìm thấy ảnh minh chứng.");
        var type = Path.GetExtension(path).ToLowerInvariant() switch { ".png" => "image/png", ".webp" => "image/webp", _ => "image/jpeg" };
        return PhysicalFile(path, type);
    }
}
