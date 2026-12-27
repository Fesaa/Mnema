using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Mnema.Models.Entities.Attributes;
using Mnema.Models.Entities.Interfaces;

namespace Mnema.Models.Entities.Authentication;

public class AuthKey: IDatabaseEntity, IEntityDate
{
    public Guid Id { get; set; }

    public required string Name { get; set; } = string.Empty;

    public required List<string> Roles { get; set; } = [];

    [ProtectedColumn]
    public required string Key { get; set; } = string.Empty;

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
