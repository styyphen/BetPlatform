using System.Reflection;

namespace BetPlatform.ArchitectureTests;

internal sealed record ServiceBoundary(string AssemblyName, string NamespacePrefix);

internal static class ArchitecturePolicy
{
    public const string ProductApiAssemblyName = "BetPlatform.Edge.ProductApi";
    public const string ProductApiNamespacePrefix = "BetPlatform.Edge.ProductApi";

    public const string CoreAssemblyName = "BetPlatform.CorePlatform";
    public const string CoreNamespacePrefix = "BetPlatform.CorePlatform";

    public static readonly ServiceBoundary[] ServiceBoundaries =
    [
        new("BetPlatform.Services.TradingOdds", "BetPlatform.Services.TradingOdds"),
        new("BetPlatform.Services.RiskFraud", "BetPlatform.Services.RiskFraud"),
        new("BetPlatform.Services.Compliance", "BetPlatform.Services.Compliance"),
        new("BetPlatform.Services.Payments", "BetPlatform.Services.Payments"),
        new("BetPlatform.Services.Bonus", "BetPlatform.Services.Bonus"),
        new("BetPlatform.Services.Notification", "BetPlatform.Services.Notification"),
        new("BetPlatform.Services.ReportingReconciliation", "BetPlatform.Services.ReportingReconciliation"),
        new("BetPlatform.Services.OperatorIntegration", "BetPlatform.Services.OperatorIntegration"),
        new("BetPlatform.Services.Catalog", "BetPlatform.Services.Catalog"),
        new("BetPlatform.Services.Identity", "BetPlatform.Services.Identity")
    ];

    // When true, missing target assemblies fail tests instead of being skipped.
    public static bool StrictTargetResolution =>
        string.Equals(
            Environment.GetEnvironmentVariable("ARCH_TEST_STRICT_TARGETS"),
            "true",
            StringComparison.OrdinalIgnoreCase);

    public static Assembly? TryLoadAssembly(string assemblyName)
    {
        try
        {
            return Assembly.Load(new AssemblyName(assemblyName));
        }
        catch (FileNotFoundException)
        {
            // Fall through to file-based probing.
        }
        catch (FileLoadException)
        {
            // Fall through to file-based probing.
        }
        catch (BadImageFormatException)
        {
            // Fall through to file-based probing.
        }

        return TryLoadAssemblyFromBuildOutput(assemblyName);
    }

    private static Assembly? TryLoadAssemblyFromBuildOutput(string assemblyName)
    {
        var assemblyRoot = ResolveAssemblySearchRoot();
        if (assemblyRoot is null || !Directory.Exists(assemblyRoot))
        {
            return null;
        }

        var candidate = Directory
            .EnumerateFiles(assemblyRoot, $"{assemblyName}.dll", SearchOption.AllDirectories)
            .Where(path => path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}ref{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .Select(path => new FileInfo(path))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .FirstOrDefault();

        if (candidate is null)
        {
            return null;
        }

        try
        {
            return Assembly.LoadFrom(candidate.FullName);
        }
        catch (FileLoadException)
        {
            return null;
        }
        catch (BadImageFormatException)
        {
            return null;
        }
    }

    private static string? ResolveAssemblySearchRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("ARCH_TEST_ASSEMBLY_ROOT");
        if (!string.IsNullOrWhiteSpace(configuredRoot))
        {
            return configuredRoot;
        }

        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var testsDir = Path.Combine(current.FullName, "tests");
            var infraDir = Path.Combine(current.FullName, "infra");
            if (Directory.Exists(testsDir) && Directory.Exists(infraDir))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        return null;
    }
}
