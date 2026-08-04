using System;
using System.Linq;
using System.Reflection;
using GrantFlow.Domain.Common;
using Xunit;

namespace GrantFlow.Domain.Tests
{
    /// <summary>
    /// Executable enforcement of the architecture the whole repository is built on.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rule "the domain layer must not depend on infrastructure" is stated in ADR-0002
    /// and repeated in the coding standards. Neither of those stops anyone adding a package
    /// reference at half past four on a Friday. This does.
    /// </para>
    /// <para>
    /// The violation is never dramatic. It is one developer needing a single value from
    /// Dataverse inside a rule, adding the SDK reference, and shipping. Nothing breaks that
    /// day. What breaks is the property that made the rules testable at all — and by the
    /// time that is noticed, twenty rules depend on the reference and the cost of reversing
    /// it is a quarter.
    /// </para>
    /// </remarks>
    public class ArchitectureTests
    {
        private static readonly Assembly Domain = typeof(Money).Assembly;

        private static readonly string[] ForbiddenDependencyPrefixes =
        {
            "Microsoft.Xrm",
            "Microsoft.Crm",
            "Microsoft.PowerPlatform",
            "Microsoft.Dynamics",
            "Microsoft.Azure",
            "Azure.",
            "Microsoft.Extensions",
            "Microsoft.Data",
            "System.Data.SqlClient",
            "Microsoft.AspNetCore",
            "Newtonsoft.Json"
        };

        [Fact]
        public void The_domain_layer_takes_no_dependency_on_infrastructure()
        {
            var referenced = Domain.GetReferencedAssemblies().Select(a => a.Name ?? string.Empty).ToList();

            var violations = referenced
                .Where(name => ForbiddenDependencyPrefixes.Any(
                    prefix => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            Assert.True(
                violations.Count == 0,
                "GrantFlow.Domain must stay free of infrastructure dependencies so the same " +
                "compiled rules can run inside a Dataverse plugin, an Azure Function and this " +
                "test suite. Offending references: " + string.Join(", ", violations));
        }

        [Fact]
        public void The_domain_layer_targets_netstandard_so_every_host_can_load_it()
        {
            // Retargeting this to net8.0 would compile, pass every other test, and silently
            // make the library unloadable by the .NET Framework plugin sandbox — a failure
            // that appears at solution import, not at build.
            var target = Domain
                .GetCustomAttribute<System.Runtime.Versioning.TargetFrameworkAttribute>()
                ?.FrameworkName ?? string.Empty;

            Assert.StartsWith(".NETStandard", target, StringComparison.Ordinal);
        }

        [Fact]
        public void The_domain_layer_does_not_read_the_system_clock()
        {
            // Time is an input. A rule that calls DateTime.Now cannot be tested at a boundary,
            // behaves differently in a batch re-run than it did on the day, and cannot be
            // reproduced when a decision is challenged months later.
            var offenders = Domain.GetTypes()
                .Where(t => t.Namespace != null && !t.Name.StartsWith('<'))
                .SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Static))
                .Where(p => p.PropertyType == typeof(DateTime))
                .Select(p => $"{p.DeclaringType?.Name}.{p.Name}")
                .ToList();

            Assert.True(
                offenders.Count == 0,
                "Static DateTime members invite clock reads inside business rules. Pass the " +
                "evaluation date in instead. Offenders: " + string.Join(", ", offenders));
        }

        [Fact]
        public void Every_public_domain_type_lives_in_a_named_subnamespace()
        {
            // Types dropped into the root namespace are a reliable early sign that a layer is
            // losing its shape.
            var rootTypes = Domain.GetExportedTypes()
                .Where(t => string.Equals(t.Namespace, "GrantFlow.Domain", StringComparison.Ordinal))
                .Select(t => t.Name)
                .ToList();

            Assert.True(
                rootTypes.Count == 0,
                "Public types must sit in a subnamespace: " + string.Join(", ", rootTypes));
        }

        [Fact]
        public void The_domain_layer_exposes_no_mutable_public_static_state()
        {
            // Plugins run concurrently inside a shared sandbox. Mutable static state there is
            // a cross-request data leak waiting for enough traffic to find it.
            var offenders = Domain.GetExportedTypes()
                .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static))
                .Where(f => !f.IsInitOnly && !f.IsLiteral)
                .Select(f => $"{f.DeclaringType?.Name}.{f.Name}")
                .ToList();

            Assert.True(
                offenders.Count == 0,
                "Mutable public static fields are not safe in the plugin sandbox: " +
                string.Join(", ", offenders));
        }
    }
}
