using System;
using GrantFlow.Domain.Common;
using Microsoft.Xrm.Sdk;

namespace GrantFlow.Plugins.Infrastructure
{
    /// <summary>
    /// The slice of the Dataverse execution context a plugin actually needs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="IServiceProvider"/> hands a plugin an untyped bag it must cast its way out
    /// of, in the same eight lines, at the top of every plugin anyone ever writes. Those
    /// eight lines are also where the mistakes live: retrieving the wrong service, forgetting
    /// the image is absent on Create, using the system user service where the calling user's
    /// privileges should apply.
    /// </para>
    /// <para>
    /// Doing the casting once, behind an interface, means each plugin starts at its actual
    /// job — and means the adapters can be exercised without a Dataverse organisation.
    /// </para>
    /// </remarks>
    public interface IPluginContext
    {
        /// <summary>
        /// The platform's correlation identifier, shared by every operation in this chain.
        /// </summary>
        /// <remarks>
        /// The single most useful value in a plugin. It is what turns "a user reports an
        /// error" into a query that returns every plugin, workflow and integration call the
        /// original request set off. It is propagated to every downstream service call.
        /// </remarks>
        Guid CorrelationId { get; }

        /// <summary>How deep in a chain of triggered operations this execution sits.</summary>
        int Depth { get; }

        /// <summary>The message being processed, for example <c>Update</c>.</summary>
        string MessageName { get; }

        /// <summary>The logical name of the primary entity.</summary>
        string PrimaryEntityName { get; }

        /// <summary>The pipeline stage this plugin is registered on.</summary>
        int Stage { get; }

        /// <summary>True when the plugin is registered asynchronously.</summary>
        bool IsAsynchronous { get; }

        /// <summary>The user whose privileges the operation runs under.</summary>
        Guid UserId { get; }

        /// <summary>The user who initiated the operation.</summary>
        Guid InitiatingUserId { get; }

        /// <summary>
        /// The platform's timestamp for this operation.
        /// </summary>
        /// <remarks>
        /// Supplied by the platform rather than read from the server clock, so every plugin
        /// in a chain agrees on what "now" is, and so a replayed or retried operation
        /// evaluates against the same instant it did the first time.
        /// </remarks>
        DateTime OperationCreatedOn { get; }

        /// <summary>True when the message carried a Target entity.</summary>
        /// <remarks>
        /// Checked by <c>PluginBase</c> before the plugin body runs, so implementations can
        /// treat <see cref="Target"/> as present.
        /// </remarks>
        bool HasTarget { get; }

        /// <summary>The record being operated on.</summary>
        /// <exception cref="InvalidOperationException">The message carried no Target.</exception>
        Entity Target { get; }

        /// <summary>The pre-operation image, where one is registered and applicable.</summary>
        Entity? PreImage { get; }

        /// <summary>The post-operation image, where one is registered and applicable.</summary>
        Entity? PostImage { get; }

        /// <summary>A service running with system privileges.</summary>
        IOrganizationService SystemService { get; }

        /// <summary>
        /// A service running with the calling user's privileges.
        /// </summary>
        /// <remarks>
        /// The default choice. Using the system service to read data on a user's behalf
        /// bypasses the security model that the rest of the solution depends on, and does so
        /// invisibly — the code works, and the access control does not.
        /// </remarks>
        IOrganizationService UserService { get; }

        /// <summary>The calling user's preferred official language.</summary>
        Language UserLanguage { get; }

        /// <summary>Writes a line to the plugin trace log.</summary>
        void Trace(string message);

        /// <summary>Writes a formatted line to the plugin trace log.</summary>
        void Trace(string format, params object[] arguments);

        /// <summary>Reads a value from the target, falling back to the pre-image.</summary>
        /// <remarks>
        /// On Update, the target contains only the columns that changed. A plugin that reads
        /// an unchanged column from the target alone gets null and acts on it — the single
        /// most common defect in Dataverse plugin code, and one that only appears when a user
        /// edits one field rather than saving the whole form.
        /// </remarks>
        T GetValue<T>(string attributeName);

        /// <summary>True when the attribute is present on the target, meaning it changed.</summary>
        bool HasChanged(string attributeName);
    }
}
