using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

/// <summary>
/// Identifies the explicitly selected interest convention used to build a loan
/// repayment schedule. Values are persisted so later policy additions do not
/// reinterpret existing contracts.
/// </summary>
public enum BankLoanCalculationConvention : byte
{
    NominalAnnualRateDividedBy12 = 1
}

public enum BankLoanContractStatus : byte
{
    Active = 1,
    Completed = 2,
    Cancelled = 3
}

/// <summary>
/// Contract-specific terms for a bank loan received by a financial book.
/// The related FinancialObligation remains the shared payable/settlement record.
/// This aggregate stores the terms needed to reproduce the contractual schedule.
/// </summary>
public sealed class BankLoanContract : AggregateRoot
{
    public const int MaxContractNumberLength = 100;
    public const int MaxInstallments = BankLoanInstallmentCalculator.MaxInstallments;
    public const decimal MaxNominalAnnualRate = 999999999.9999999999m;

    public Guid FinancialBookId { get; private set; }
    public Guid FinancialObligationId { get; private set; }
    public string ContractNumber { get; private set; } = null!;
    public DateOnly DisbursementDate { get; private set; }
    public decimal PrincipalAmount { get; private set; }
    public string PrincipalCurrency { get; private set; } = null!;
    public Money Principal => new(PrincipalAmount, PrincipalCurrency);
    public decimal NominalAnnualRate { get; private set; }
    public BankLoanCalculationConvention CalculationConvention { get; private set; }
    public DateOnly FirstInstallmentDate { get; private set; }
    public int InstallmentCount { get; private set; }
    public BankLoanContractStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private BankLoanContract() : base(Guid.NewGuid()) { }

    private BankLoanContract(
        Guid id,
        Guid financialBookId,
        Guid financialObligationId,
        string contractNumber,
        DateOnly disbursementDate,
        Money principal,
        decimal nominalAnnualRate,
        BankLoanCalculationConvention calculationConvention,
        DateOnly firstInstallmentDate,
        int installmentCount,
        DateTimeOffset createdAt) : base(id)
    {
        FinancialBookId = financialBookId;
        FinancialObligationId = financialObligationId;
        ContractNumber = contractNumber;
        DisbursementDate = disbursementDate;
        PrincipalAmount = principal.Amount;
        PrincipalCurrency = principal.Currency;
        NominalAnnualRate = nominalAnnualRate;
        CalculationConvention = calculationConvention;
        FirstInstallmentDate = firstInstallmentDate;
        InstallmentCount = installmentCount;
        Status = BankLoanContractStatus.Active;
        CreatedAt = createdAt;
    }

    public static BankLoanContract Create(
        Guid id,
        Guid financialBookId,
        Guid financialObligationId,
        string contractNumber,
        DateOnly disbursementDate,
        Money principal,
        decimal nominalAnnualRate,
        DateOnly firstInstallmentDate,
        int installmentCount,
        DateTimeOffset createdAt,
        BankLoanCalculationConvention calculationConvention =
            BankLoanCalculationConvention.NominalAnnualRateDividedBy12)
    {
        if (financialBookId == Guid.Empty)
            throw new ArgumentException("Financial book id cannot be empty.", nameof(financialBookId));
        if (financialObligationId == Guid.Empty)
            throw new ArgumentException("Financial obligation id cannot be empty.", nameof(financialObligationId));

        if (string.IsNullOrWhiteSpace(contractNumber))
            throw new ArgumentException("Bank loan contract number is required.", nameof(contractNumber));
        var normalizedContractNumber = contractNumber.Trim();
        if (normalizedContractNumber.Length > MaxContractNumberLength)
            throw new ArgumentException(
                $"Contract number cannot exceed {MaxContractNumberLength} characters.", nameof(contractNumber));

        if (principal.Amount <= 0m)
            throw new ArgumentOutOfRangeException(nameof(principal), "Loan principal must be positive.");
        if (nominalAnnualRate < 0m || nominalAnnualRate > MaxNominalAnnualRate)
            throw new ArgumentOutOfRangeException(nameof(nominalAnnualRate),
                $"Annual rate must be between zero and {MaxNominalAnnualRate}.");
        if (installmentCount is < 1 or > MaxInstallments)
            throw new ArgumentOutOfRangeException(nameof(installmentCount),
                $"Installment count must be between 1 and {MaxInstallments}.");
        if (firstInstallmentDate <= disbursementDate)
            throw new ArgumentException(
                "The first installment date must be after the disbursement date.", nameof(firstInstallmentDate));
        if (!Enum.IsDefined(calculationConvention))
            throw new ArgumentOutOfRangeException(nameof(calculationConvention));

        return new BankLoanContract(
            id, financialBookId, financialObligationId, normalizedContractNumber,
            disbursementDate, principal, nominalAnnualRate, calculationConvention,
            firstInstallmentDate, installmentCount, createdAt);
    }

    /// <summary>
    /// Calculates a schedule only when its dates match the recorded contract terms.
    /// The returned rows are calculations; persistence/finalization is handled by
    /// the application workflow in a later layer.
    /// </summary>
    public IReadOnlyList<BankLoanInstallmentCalculation> CalculateSchedule(
        IReadOnlyList<DateOnly> dueDates)
    {
        ArgumentNullException.ThrowIfNull(dueDates);
        if (dueDates.Count != InstallmentCount)
            throw new ArgumentException(
                "The number of due dates must match the contract installment count.", nameof(dueDates));
        if (dueDates.Count == 0 || dueDates[0] != FirstInstallmentDate)
            throw new ArgumentException(
                "The first due date must match the contract first installment date.", nameof(dueDates));
        if (dueDates.Any(date => date <= DisbursementDate))
            throw new ArgumentException(
                "Every installment due date must be after the disbursement date.", nameof(dueDates));

        return CalculationConvention switch
        {
            BankLoanCalculationConvention.NominalAnnualRateDividedBy12 =>
                BankLoanInstallmentCalculator.Calculate(Principal, NominalAnnualRate, dueDates),
            _ => throw new InvalidOperationException("The stored bank loan calculation convention is not supported.")
        };
    }

    public void Complete()
    {
        if (Status != BankLoanContractStatus.Active)
            throw new DomainException("Only an active bank loan contract can be completed.");
        Status = BankLoanContractStatus.Completed;
    }

    public void Cancel()
    {
        if (Status != BankLoanContractStatus.Active)
            throw new DomainException("Only an active bank loan contract can be cancelled.");
        Status = BankLoanContractStatus.Cancelled;
    }
}
