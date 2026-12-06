using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Frosty.Data;

/// <remarks>
///     A future instanced logger implementation is planned, at that point this file is not needed.
/// </remarks>
public static class FrostyLogger
{
    /// <summary>
    ///     Use <cref cref="NullLogger"/>. No null check needed.
    /// </summary>
    /// <remarks>
    ///     Do not use the logger as a progress reporter.
    /// </remarks>
    public static ILogger Logger { get; set; } = NullLogger.Instance;

    /// <summary>
    ///     The progress of the current task.
    /// </summary>
    public static IProgress<double>? Progress { get; set; }
}