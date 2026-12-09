using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Abstractions;
using System.Linq;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Mnema.Common.Extensions;
using Mnema.Common.Helpers;
using Mnema.Models.DTOs.IO;
using Mnema.Models.Internal;

namespace Mnema.Server.Controllers;

public class IoController(
    ILogger<IoController> logger,
    ApplicationConfiguration applicationConfiguration,
    IFileSystem fileSystem
) : BaseApiController
{
    [HttpPost("ls")]
    public ActionResult<List<ListDirEntryDto>> ListDir(ListDirRequestDto request)
    {
        if (PathHelper.ContainsTraversal(request.Directory))
            return BadRequest();

        if (OperatingSystem.IsWindows() && PathHelper.IsRootMode(applicationConfiguration.BaseDir)
                                        && string.IsNullOrEmpty(PathHelper.Normalize(request.Directory).Trim('/')))
        {
            return Ok(ListDrives());
        }

        string dir;
        try
        {
            dir = applicationConfiguration.FullPath(request.Directory);
        }
        catch (ArgumentException)
        {
            return BadRequest();
        }

        if (!fileSystem.Directory.Exists(dir))
            return BadRequest("Directory does not exist");

        var dirEntries = fileSystem.Directory.EnumerateFileSystemEntries(dir)
            .Select(entry =>
            {
                var isDirectory = fileSystem.Directory.Exists(entry);
                if (!(isDirectory || request.ShowFiles)) return null;

                return new ListDirEntryDto(fileSystem.Path.GetFileName(entry), isDirectory);
            })
            .WhereNotNull()
            .OrderByDescending(entry => entry.Dir)
            .ThenBy(entry => entry.Name)
            .ToList();

        return Ok(dirEntries);
    }

    [HttpPost("create")]
    [Authorize(Roles.CreateDirectory)]
    public IActionResult CreateDir(CreateDirRequestDto request)
    {
        if (PathHelper.ContainsTraversal(request.BaseDir) || PathHelper.ContainsTraversal(request.NewDir))
            return BadRequest();

        var newDir = PathHelper.Normalize(request.NewDir).Trim('/');
        if (string.IsNullOrWhiteSpace(newDir))
            return BadRequest("Directory name must not be empty");

        string baseDir;
        try
        {
            baseDir = applicationConfiguration.FullPath(request.BaseDir);
        }
        catch (ArgumentException)
        {
            return BadRequest();
        }

        if (!fileSystem.Directory.Exists(baseDir))
            return BadRequest("Base directory does not exist");

        // Nested names stay allowed, but every segment must be a valid name on the host OS
        var fullDir = fileSystem.Path.Join(newDir.Split('/')
            .Select(segment => PathHelper.SanitizeSegment(segment))
            .Prepend(baseDir)
            .ToArray());

        fileSystem.Directory.CreateDirectory(fullDir);

        return Ok();
    }

    private List<ListDirEntryDto> ListDrives()
    {
        return fileSystem.DriveInfo.GetDrives()
            .Where(d => d.IsReady)
            .Select(d => new ListDirEntryDto(d.Name.TrimEnd('\\', '/'), true))
            .OrderBy(d => d.Name)
            .ToList();
    }
}
