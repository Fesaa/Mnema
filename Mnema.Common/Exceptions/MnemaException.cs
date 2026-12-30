using System;

namespace Mnema.Common.Exceptions;

public class MnemaException : LocalizedException
{
    public MnemaException(string key, params object?[] arguments) : base(null, key, arguments) {}

    public MnemaException(Exception? innerException, string key, params object?[] arguments) : base(innerException, key, arguments) {}
}
