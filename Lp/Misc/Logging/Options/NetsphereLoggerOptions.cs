// Copyright (c) All contributors. All rights reserved. Licensed under the MIT license.

namespace Lp.Logging;

/// <summary>
/// The options of the separate log file for the network. They have a type of their own, because the options of a file log are found by their type.
/// </summary>
public record class NetsphereLoggerOptions : FileLogOutputOptions
{
}
