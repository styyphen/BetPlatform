using System.Reflection;
using NetArchTest.Rules;
using Xunit;
using Xunit.Sdk;

namespace BetPlatform.ArchitectureTests;

public sealed class DependencyPolicyTests
{
    [Fact]
    public void ProductApi_MustNotDependOn_ServiceImplementations()
    {
        var productApiAssembly = LoadTargetAssembly(ArchitecturePolicy.ProductApiAssemblyName);
        if (productApiAssembly is null)
        {
            return;
        }

        var forbiddenServiceNamespaces = ArchitecturePolicy.ServiceBoundaries
            .Select(x => x.NamespacePrefix)
            .ToArray();

        var result = Types.InAssembly(productApiAssembly)
            .That().ResideInNamespace(ArchitecturePolicy.ProductApiNamespacePrefix)
            .ShouldNot().HaveDependencyOnAny(forbiddenServiceNamespaces)
            .GetResult();

        AssertResultIsSuccessful(
            result,
            nameof(ProductApi_MustNotDependOn_ServiceImplementations));
    }

    [Fact]
    public void CorePlatform_MustNotDependOn_ServiceImplementations()
    {
        var coreAssembly = LoadTargetAssembly(ArchitecturePolicy.CoreAssemblyName);
        if (coreAssembly is null)
        {
            return;
        }

        var forbiddenServiceNamespaces = ArchitecturePolicy.ServiceBoundaries
            .Select(x => x.NamespacePrefix)
            .ToArray();

        var result = Types.InAssembly(coreAssembly)
            .That().ResideInNamespace(ArchitecturePolicy.CoreNamespacePrefix)
            .ShouldNot().HaveDependencyOnAny(forbiddenServiceNamespaces)
            .GetResult();

        AssertResultIsSuccessful(
            result,
            nameof(CorePlatform_MustNotDependOn_ServiceImplementations));
    }

    [Fact]
    public void Services_MustNotDependOn_OtherServiceImplementations()
    {
        var allServiceNamespaces = ArchitecturePolicy.ServiceBoundaries
            .Select(x => x.NamespacePrefix)
            .ToArray();

        foreach (var service in ArchitecturePolicy.ServiceBoundaries)
        {
            var serviceAssembly = LoadTargetAssembly(service.AssemblyName);
            if (serviceAssembly is null)
            {
                continue;
            }

            var forbiddenServiceNamespaces = allServiceNamespaces
                .Where(ns => !string.Equals(ns, service.NamespacePrefix, StringComparison.Ordinal))
                .ToArray();

            var result = Types.InAssembly(serviceAssembly)
                .That().ResideInNamespace(service.NamespacePrefix)
                .ShouldNot().HaveDependencyOnAny(forbiddenServiceNamespaces)
                .GetResult();

            AssertResultIsSuccessful(
                result,
                $"{nameof(Services_MustNotDependOn_OtherServiceImplementations)} [{service.AssemblyName}]");
        }
    }

    [Fact]
    public void PolicyConfiguration_MustDeclare_ServiceBoundaries()
    {
        Assert.NotEmpty(ArchitecturePolicy.ServiceBoundaries);
    }

    private static Assembly? LoadTargetAssembly(string assemblyName)
    {
        var assembly = ArchitecturePolicy.TryLoadAssembly(assemblyName);
        if (assembly is not null)
        {
            return assembly;
        }

        if (ArchitecturePolicy.StrictTargetResolution)
        {
            throw new XunitException($"Could not load assembly '{assemblyName}'.");
        }

        return null;
    }

    private static string BuildFailureMessage(string testName, IReadOnlyCollection<string> failingTypes)
    {
        if (failingTypes.Count == 0)
        {
            return $"{testName} failed with unknown dependency violations.";
        }

        return $"{testName} dependency violations:{Environment.NewLine}{string.Join(Environment.NewLine, failingTypes)}";
    }

    private static void AssertResultIsSuccessful(TestResult result, string testName)
    {
        if (result.IsSuccessful)
        {
            return;
        }

        var failingTypes = result.FailingTypeNames ?? Array.Empty<string>();
        throw new XunitException(BuildFailureMessage(testName, failingTypes));
    }
}
