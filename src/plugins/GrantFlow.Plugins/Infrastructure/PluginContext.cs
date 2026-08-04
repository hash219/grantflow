using System;
using GrantFlow.Domain.Common;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace GrantFlow.Plugins.Infrastructure
{
    /// <summary>
    /// Adapts the Dataverse <see cref="IServiceProvider"/> to <see cref="IPluginContext"/>.
    /// </summary>
    /// <remarks>
    /// The only place in the plugin assembly that casts out of the service provider. If that
    /// casting is wrong, it is wrong in one file with one set of tests, rather than subtly
    /// different in each of thirty plugins.
    /// </remarks>
    internal sealed class PluginContext : IPluginContext
    {
        private readonly IPluginExecutionContext _execution;
        private readonly ITracingService _tracing;
        private readonly IOrganizationServiceFactory _factory;
        private readonly string _pluginName;

        private IOrganizationService? _systemService;
        private IOrganizationService? _userService;
        private Language? _userLanguage;

        public PluginContext(IServiceProvider serviceProvider, string pluginName)
        {
            if (serviceProvider == null)
            {
                throw new ArgumentNullException(nameof(serviceProvider));
            }

            _pluginName = pluginName;
            _execution = (IPluginExecutionContext)serviceProvider.GetService(typeof(IPluginExecutionContext));
            _tracing = (ITracingService)serviceProvider.GetService(typeof(ITracingService));
            _factory = (IOrganizationServiceFactory)serviceProvider.GetService(typeof(IOrganizationServiceFactory));
        }

        public Guid CorrelationId => _execution.CorrelationId;

        public int Depth => _execution.Depth;

        public string MessageName => _execution.MessageName;

        public string PrimaryEntityName => _execution.PrimaryEntityName;

        public int Stage => _execution.Stage;

        public bool IsAsynchronous => _execution.Mode == 1;

        public Guid UserId => _execution.UserId;

        public Guid InitiatingUserId => _execution.InitiatingUserId;

        public DateTime OperationCreatedOn => _execution.OperationCreatedOn;

        public bool HasTarget => TryGetTarget() != null;

        public Entity Target =>
            TryGetTarget() ?? throw new InvalidOperationException(
                "This message carried no Target entity. Check HasTarget, or correct the step registration.");

        public Entity? PreImage =>
            _execution.PreEntityImages.Contains("PreImage") ? _execution.PreEntityImages["PreImage"] : null;

        public Entity? PostImage =>
            _execution.PostEntityImages.Contains("PostImage") ? _execution.PostEntityImages["PostImage"] : null;

        private Entity? TryGetTarget() =>
            _execution.InputParameters.Contains("Target") && _execution.InputParameters["Target"] is Entity target
                ? target
                : null;

        public IOrganizationService SystemService =>
            _systemService ?? (_systemService = _factory.CreateOrganizationService(null));

        public IOrganizationService UserService =>
            _userService ?? (_userService = _factory.CreateOrganizationService(_execution.UserId));

        public Language UserLanguage
        {
            get
            {
                if (_userLanguage.HasValue)
                {
                    return _userLanguage.Value;
                }

                _userLanguage = RetrieveUserLanguage();
                return _userLanguage.Value;
            }
        }

        public void Trace(string message)
        {
            // The trace log is the only diagnostic surface inside the sandbox, and it is
            // discarded unless tracing is enabled or the plugin throws. Prefixing the plugin
            // name and correlation identifier is what makes a captured log usable when it
            // turns up detached from the request that produced it.
            _tracing?.Trace("[{0}] [{1:D}] {2}", _pluginName, CorrelationId, message);
        }

        public void Trace(string format, params object[] arguments)
        {
            if (arguments == null || arguments.Length == 0)
            {
                Trace(format);
                return;
            }

            Trace(string.Format(System.Globalization.CultureInfo.InvariantCulture, format, arguments));
        }

        public T GetValue<T>(string attributeName)
        {
            var target = TryGetTarget();

            if (target != null && target.Contains(attributeName))
            {
                return target.GetAttributeValue<T>(attributeName);
            }

            var preImage = PreImage;

            if (preImage != null && preImage.Contains(attributeName))
            {
                return preImage.GetAttributeValue<T>(attributeName);
            }

            // An absent attribute is normal, not exceptional — the caller decides what a
            // missing value means for its rule.
            return default!;
        }

        public bool HasChanged(string attributeName)
        {
            var target = TryGetTarget();
            return target != null && target.Contains(attributeName);
        }

        /// <summary>
        /// Reads the calling user's language from their personal settings.
        /// </summary>
        /// <remarks>
        /// <para>
        /// One targeted retrieve of one column. It runs on the system service because a user
        /// is always permitted to have their own language honoured, even where they cannot
        /// read the settings table.
        /// </para>
        /// <para>
        /// A failure here defaults to English rather than propagating. Being unable to
        /// determine someone's preferred language is a reason to guess, not a reason to block
        /// their work.
        /// </para>
        /// </remarks>
        private Language RetrieveUserLanguage()
        {
            try
            {
                var query = new QueryExpression("usersettings")
                {
                    ColumnSet = new ColumnSet("uilanguageid"),
                    TopCount = 1,
                    NoLock = true
                };

                query.Criteria.AddCondition("systemuserid", ConditionOperator.Equal, InitiatingUserId);

                var results = SystemService.RetrieveMultiple(query);

                if (results.Entities.Count == 0)
                {
                    return Language.English;
                }

                return LanguageCodes.FromLcid(results.Entities[0].GetAttributeValue<int>("uilanguageid"));
            }
            catch (Exception exception)
            {
                Trace("Could not resolve the user's language, defaulting to English: {0}", exception.GetType().Name);
                return Language.English;
            }
        }
    }
}
