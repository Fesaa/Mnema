using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Mnema.Models.Entities.Interfaces;
using Mnema.Models.GenericForms;

namespace Mnema.Models.DTOs;

[Form("settings.auth-keys.edit")]
public class AuthKeyDto: IDatabaseEntity
{
    public const string KeyPattern = @"^[a-zA-Z0-9!\$%()*+,\-./:;<=>@\[\\\]^_`{|}~]+$";

    public Guid Id { get; set; }

    [FormField]
    [FormRequired, FormLength(4, 32)]
    public string Name { get; set; } = string.Empty;

    [StringLength(256, MinimumLength = 8)]
    [FormField]
    [FormRequired, FormLength(8, 256), FormPattern(KeyPattern)]
    public string Key { get; set; } = string.Empty;

    [MultiTextField(ForceSingle = true)]
    public List<string> Roles { get; set; } = [];

    public DateTime CreatedUtc { get; set; }
    public DateTime LastModifiedUtc { get; set; }
}
