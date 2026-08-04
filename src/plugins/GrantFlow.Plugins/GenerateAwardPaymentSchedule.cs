using System;
using System.Collections.Generic;
using GrantFlow.Domain.Awards;
using GrantFlow.Plugins.Infrastructure;
using GrantFlow.Plugins.Mapping;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

using DomainMoney = GrantFlow.Domain.Common.Money;
using SdkMoney = Microsoft.Xrm.Sdk.Money;

namespace GrantFlow.Plugins
{
    /// <summary>
    /// Builds the instalment schedule when an award is created.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Registration:</b> post-operation, asynchronous, on Create of <c>grf_award</c>.
    /// </para>
    /// <para>
    /// Asynchronous on purpose. Creating a dozen child records is not work a user should wait
    /// on, and it does not need to block the award being created — if schedule generation
    /// fails, the award still exists and the schedule can be regenerated, which is a far
    /// better failure than an award that could not be recorded because of a downstream step.
    /// </para>
    /// <para>
    /// The arithmetic — fiscal-year boundaries, day pro-rating, exact cent allocation — is
    /// entirely in <see cref="PaymentScheduleGenerator"/>, verified by property tests across
    /// fifteen hundred generated award shapes.
    /// </para>
    /// </remarks>
    public sealed class GenerateAwardPaymentSchedule : PluginBase
    {
        private const int PostOperationStage = 40;

        /// <inheritdoc />
        public GenerateAwardPaymentSchedule()
        {
        }

        /// <inheritdoc />
        public GenerateAwardPaymentSchedule(string unsecureConfiguration, string secureConfiguration)
            : base(unsecureConfiguration, secureConfiguration)
        {
        }

        /// <inheritdoc />
        protected override void ExecuteCore(IPluginContext context)
        {
            RequireStage(context, PostOperationStage);

            var record = context.PostImage ?? context.Target;

            var award = ReadAward(context, record);

            var frequency = (InstalmentFrequency)ReadFrequency(record);
            var schedule = new PaymentScheduleGenerator().Generate(award, frequency);

            context.Trace(
                "Generated {0} instalment(s) totalling {1} across {2} fiscal year(s).",
                schedule.Count, schedule.Total, schedule.ByFiscalYear().Count);

            CreateInstalments(context, schedule);
        }

        private static Award ReadAward(IPluginContext context, Entity record)
        {
            var totalAmount = record.GetAttributeValue<SdkMoney>(Schema.Award.TotalAmount);
            var startDate = record.GetAttributeValue<DateTime?>(Schema.Award.StartDate);
            var endDate = record.GetAttributeValue<DateTime?>(Schema.Award.EndDate);

            if (totalAmount == null || !startDate.HasValue || !endDate.HasValue)
            {
                throw new InvalidPluginExecutionException(
                    "An award needs a value, a start date and an end date before a payment " +
                    "schedule can be generated.");
            }

            var institution = record.GetAttributeValue<EntityReference>(Schema.Award.Institution);
            var application = record.GetAttributeValue<EntityReference>(Schema.Award.Application);

            return new Award(
                record.Id,
                record.GetAttributeValue<string>(Schema.Award.ReferenceNumber) ?? record.Id.ToString("D"),
                application?.Id ?? Guid.Empty,
                institution?.Id ?? Guid.Empty,
                DomainMoney.FromDollars(totalAmount.Value),
                startDate.Value,
                endDate.Value,
                annualWeights: null,
                holdbackPercentage: record.GetAttributeValue<decimal>(Schema.Award.HoldbackPercentage));
        }

        private static int ReadFrequency(Entity record)
        {
            var value = record.GetAttributeValue<OptionSetValue>(Schema.Award.InstalmentFrequency);
            return value?.Value ?? (int)InstalmentFrequency.Annual;
        }

        /// <summary>
        /// Writes the instalments in a single round trip.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <c>ExecuteMultipleRequest</c> rather than a create per instalment. A twenty-year
        /// quarterly award is eighty records; eighty separate round trips is eighty times the
        /// latency for no benefit.
        /// </para>
        /// <para>
        /// <c>ContinueOnError</c> is false: a schedule is only meaningful complete. Half a
        /// schedule that sums to less than the award is worse than no schedule, because it
        /// looks finished.
        /// </para>
        /// </remarks>
        private static void CreateInstalments(IPluginContext context, PaymentSchedule schedule)
        {
            var requests = new Microsoft.Xrm.Sdk.OrganizationRequestCollection();

            foreach (var instalment in schedule.Instalments)
            {
                var entity = new Entity(Schema.Instalment.EntityName);

                entity[Schema.Instalment.Award] =
                    new EntityReference(Schema.Award.EntityName, schedule.AwardId);
                entity[Schema.Instalment.Sequence] = instalment.Sequence;
                entity[Schema.Instalment.FiscalYear] = instalment.FiscalYear.Label;
                entity[Schema.Instalment.ScheduledOn] = instalment.ScheduledOn;
                entity[Schema.Instalment.Amount] = new SdkMoney(instalment.Amount.Amount);
                entity[Schema.Instalment.IsHoldback] = instalment.IsHoldback;
                entity[Schema.Instalment.Status] = new OptionSetValue((int)instalment.Status);

                requests.Add(new Microsoft.Xrm.Sdk.Messages.CreateRequest { Target = entity });
            }

            if (requests.Count == 0)
            {
                return;
            }

            var batch = new Microsoft.Xrm.Sdk.Messages.ExecuteMultipleRequest
            {
                Requests = requests,
                Settings = new Microsoft.Xrm.Sdk.ExecuteMultipleSettings
                {
                    ContinueOnError = false,
                    ReturnResponses = false
                }
            };

            var response =
                (Microsoft.Xrm.Sdk.Messages.ExecuteMultipleResponse)context.SystemService.Execute(batch);

            // ExecuteMultiple does not throw on a failed child request; it reports the failure
            // in the response. Code that fires the batch and moves on treats a total failure
            // as a success, which is the trap this message type is best known for.
            if (response.IsFaulted)
            {
                var faults = new List<string>();

                foreach (var item in response.Responses)
                {
                    if (item.Fault != null)
                    {
                        faults.Add($"request {item.RequestIndex}: {item.Fault.Message}");
                    }
                }

                throw new InvalidPluginExecutionException(
                    "The payment schedule could not be written in full: " + string.Join("; ", faults));
            }
        }
    }
}
