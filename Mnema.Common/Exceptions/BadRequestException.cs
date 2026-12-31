using System;
using System.Collections.Generic;
using Mnema.Common.Localization;

namespace Mnema.Common.Exceptions;

public class BadRequestException : LocalizedException
{
    public BadRequestException() : this("errors.bad-request") {}

    public BadRequestException(string key, params object?[] arguments) : base(null, key, arguments) {}

    public BadRequestException(Exception? innerException, string key, params object?[] arguments) : base(innerException, key, arguments) {}

    public BadRequestException(IReadOnlyList<LocalizedText> texts) : base(texts) {}
}
