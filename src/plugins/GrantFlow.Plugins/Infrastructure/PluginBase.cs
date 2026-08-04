using System;
using System.ServiceModel;
using GrantFlow.Domain.Common;
using Microsoft.Xrm.Sdk;

namespace GrantFlow.Plugins.Infrastructure
{
    /// <summary>
    /// The base every plugin in this solution derives from.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Handles the four things that are wrong in most plugin code and are tedious to get
    /// right thirty times: recursion depth, registration guards, exception translation, and
    /// diagnostics that survive contact with a production incident.
    /// </para>
    /// <para>
    /// It is deliberately small. A base class that starts making business decisions becomes
    /// the thing every plugin has to work around.
    /// </para>
    /// </remarks>
    public abstract class PluginBase : IPlugin
    {
        /// <summary>Creates a plugin.</summary>
        /// <param name="unsecureConfiguration">Registration configuration visible to all users.</param>
        /// <param name="secureConfiguration">Registration configuration visible only to administrators.</param>
        protected PluginBase(string? unsecureConfiguration = null, string? secureConfiguration = null)
        {
            UnsecureConfiguration = unsecureConfiguration;
            SecureConfiguration = secureConfiguration;
        }

        /// <summary>Registration configuration visible to all users.</summary>
        protected string? UnsecureConfiguration { get; }

        /// <summary>
        /// Registration configuration visible only to administrators.
        /// </summary>
        /// <remarks>
        /// Not a secret store. It is not encrypted at rest in a way that satisfies a security
        /// assessment, and it travels with the solution. Credentials belong in Key Vault,
        /// reached from an Azure Function; this holds environment-specific settings at most.
        /// </remarks>
        protected string? SecureConfiguration { get; }

        /// <summary>The name used in trace output. Defaults to the concrete type's name.</summary>
        protected virtual string PluginName => GetType().Name;

        /// <summary>
        /// The depth at which this plugin stops re-entering.
        /// </summary>
        /// <remarks>
        /// A plugin on Update that updates its own record re-triggers itself. The platform
        /// eventually stops it, but only after the operation has run several times and
        /// several times' worth of side effects have happened. Stopping at a declared depth
        /// makes the boundary intentional rather than a platform backstop.
        /// </remarks>
        protected virtual int MaximumDepth => 2;

        /// <inheritdoc />
        public void Execute(IServiceProvider serviceProvider)
        {
            var context = new PluginContext(serviceProvider, PluginName);

            try
            {
                if (context.Depth > MaximumDepth)
                {
                    context.Trace(
                        "Skipping: depth {0} exceeds the maximum of {1}. This is the recursion guard, " +
                        "not an error.",
                        context.Depth, MaximumDepth);
                    return;
                }

                if (!context.HasTarget)
                {
                    context.Trace("Skipping: no Target entity in the input parameters.");
                    return;
                }

                if (!ShouldExecute(context))
                {
                    context.Trace("Skipping: the plugin's own precondition was not met.");
                    return;
                }

                context.Trace(
                    "Executing on {0} {1} at stage {2}, depth {3}.",
                    context.MessageName, context.PrimaryEntityName, context.Stage, context.Depth);

                ExecuteCore(context);

                context.Trace("Completed.");
            }
            catch (InvalidPluginExecutionException)
            {
                // Already a message intended for a user. Wrapping it again would replace a
                // specific, actionable explanation with a generic one.
                throw;
            }
            catch (FaultException<OrganizationServiceFault> fault)
            {
                context.Trace(
                    "Platform fault {0}: {1}", fault.Detail.ErrorCode, fault.Detail.Message);

                throw new InvalidPluginExecutionException(
                    GenericFailureMessage(context.UserLanguage), fault);
            }
            catch (Exception exception)
            {
                // The trace log gets the detail; the user gets a message that does not leak
                // internals. An unhandled exception type here is a defect, and the correlation
                // identifier in the trace is what makes it findable afterwards.
                context.Trace(
                    "Unhandled {0}: {1}{2}{3}",
                    exception.GetType().FullName, exception.Message, Environment.NewLine, exception.StackTrace);

                throw new InvalidPluginExecutionException(
                    GenericFailureMessage(context.UserLanguage), exception);
            }
        }

        /// <summary>The plugin's actual work.</summary>
        protected abstract void ExecuteCore(IPluginContext context);

        /// <summary>
        /// A guard evaluated before <see cref="ExecuteCore"/>. Override to narrow when the
        /// plugin runs.
        /// </summary>
        protected virtual bool ShouldExecute(IPluginContext context) => true;

        /// <summary>
        /// Asserts the plugin is registered where it expects to be.
        /// </summary>
        /// <remarks>
        /// Registration lives outside the code, in a tool, and drifts. A plugin written for
        /// pre-operation that ends up registered post-operation will run and will not work —
        /// silently, because writing to the target after the platform has saved it changes
        /// nothing. Failing loudly at execution beats debugging that.
        /// </remarks>
        protected static void RequireStage(IPluginContext context, int expectedStage)
        {
            if (context.Stage != expectedStage)
            {
                throw new InvalidPluginExecutionException(
                    $"{context.MessageName} is registered on stage {context.Stage} but this plugin " +
                    $"requires stage {expectedStage}. Correct the plugin step registration.");
            }
        }

        /// <summary>Asserts the plugin is registered synchronously.</summary>
        /// <remarks>
        /// Validation that must prevent a save has to run synchronously. Registered
        /// asynchronously, it runs after the record is committed and rejects data that is
        /// already saved.
        /// </remarks>
        protected static void RequireSynchronous(IPluginContext context)
        {
            if (context.IsAsynchronous)
            {
                throw new InvalidPluginExecutionException(
                    "This plugin enforces a rule that must prevent the operation and therefore has " +
                    "to be registered synchronously. Correct the plugin step registration.");
            }
        }

        private static string GenericFailureMessage(Language language) =>
            language == Language.French
                ? "Une erreur imprévue s'est produite. Le personnel du programme a été avisé. " +
                  "Veuillez réessayer; si l'erreur persiste, communiquez avec le soutien."
                : "An unexpected error occurred. Programme staff have been notified. Please try " +
                  "again; if the error persists, contact support.";
    }
}
