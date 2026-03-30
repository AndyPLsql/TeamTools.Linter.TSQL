using System;
using System.Diagnostics.CodeAnalysis;
using TeamTools.TSQL.ExpressionEvaluator.BuiltInFunctions.ArgumentDto;
using TeamTools.TSQL.ExpressionEvaluator.BuiltInFunctions.ArgumentValidators;
using TeamTools.TSQL.ExpressionEvaluator.Routines;
using TeamTools.TSQL.ExpressionEvaluator.TypeHandling;
using TeamTools.TSQL.ExpressionEvaluator.Values;

namespace TeamTools.TSQL.ExpressionEvaluator.BuiltInFunctions.DateFunctions
{
    public class EndOfMonth : SqlGenericFunctionHandler<EndOfMonth.EndOfMonthArgs>
    {
        private static readonly int MinArgumentCount = 1;
        private static readonly int MaxArgumentCount = 2;
        private static readonly string FuncName = "EOMONTH";
        private static readonly string OutputType = TSqlDomainAttributes.Types.Date;

        public EndOfMonth() : base(FuncName, MinArgumentCount, MaxArgumentCount)
        {
        }

        public override bool ValidateArgumentValues(CallSignature<EndOfMonthArgs> call)
        {
            return ValidationScenario
                .For("DATE_VALUE", call.RawArgs[0], call.Context)
                .When(ArgumentIsValue.Validate)
                .And(ArgumentIsValidDateTime.Validate)
                .Then(d => call.ValidatedArgs.DateValue = d)
            && (call.RawArgs.Count < 2
                || ValidationScenario
                    .For("MONTH_TO_ADD", call.RawArgs[1], call.Context)
                    .When(ArgumentIsValue.Validate)
                    .And(ArgumentIsValidInt.Validate)
                    .Then(n => call.ValidatedArgs.MonthToAdd = n));
        }

        protected override string DoEvaluateResultType(CallSignature<EndOfMonthArgs> call) => OutputType;

        protected override SqlValue DoEvaluateResultValue(CallSignature<EndOfMonthArgs> call)
        {
            var value = call.Context.Converter.ImplicitlyConvert<SqlDateOnlyValue>(base.DoEvaluateResultValue(call));
            if (value is null || call.ValidatedArgs.DateValue?.IsPreciseValue != true)
            {
                return value;
            }

            if (call.ValidatedArgs.DateValue.IsNull || call.ValidatedArgs.MonthToAdd?.IsNull == true)
            {
                return call.ResultTypeHandler.ValueFactory.NewNull(call.Context.NewSource.Node);
            }

            if (call.ValidatedArgs.MonthToAdd?.IsPreciseValue == false)
            {
                return value;
            }

            try
            {
                var inputDate = call.ValidatedArgs.DateValue.Value;
                if (call.ValidatedArgs.MonthToAdd != null)
                {
                    inputDate = inputDate.AddMonths(call.ValidatedArgs.MonthToAdd.Value);
                }

                var newDate = GetLastDayOfMonth(inputDate);
                return value.ChangeTo(newDate, call.Context.NewSource);
            }
            catch (ArgumentOutOfRangeException)
            {
                call.Context.ArgumentOutOfRange("MONTH_TO_ADD");
                return value;
            }
        }

        private static DateTime GetLastDayOfMonth(DateTime date)
        {
            return new DateTime(date.Year, date.Month, DateTime.DaysInMonth(date.Year, date.Month));
        }

        [ExcludeFromCodeCoverage]
        public sealed class EndOfMonthArgs
        {
            public SqlDateTimeValue DateValue { get; set; }

            public SqlIntTypeValue MonthToAdd { get; set; }
        }
    }
}
