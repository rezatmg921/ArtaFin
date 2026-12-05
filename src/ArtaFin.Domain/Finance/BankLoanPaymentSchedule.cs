using ArtaFin.Domain.Common;

namespace ArtaFin.Domain.Finance;

public enum BankLoanPaymentScheduleStatus : byte
{
    Draft = 1,
    Finalized = 2,
    Superseded = 3
}

/// <summary>
/// Immutable amortization terms for one version of a bank loan schedule.
/// Revisions create a new version; finalized schedule rows are never edited.
/// </summary>
public sealed class BankLoanPaymentSchedule : AggregateRoot
{
    public const int MaxInstallments = BankLoanInstallmentCalculator.MaxInstallments;

    private readonly List<BankLoanPaymentScheduleLine> _installments = [];

    private BankLoanPaymentSchedule(
        Guid id,
        Guid financialBookId,
        Guid bankLoanContractId,
        int version,
        Guid? supersedesScheduleId,
        Guid createdBy,
        DateTimeOffset createdAt) : base(id)
    {
        FinancialBookId = financialBookId;
        BankLoanContractId = bankLoanContractId;
        Version = version;
        SupersedesScheduleId = supersedesScheduleId;
        CreatedBy = createdBy;
        CreatedAt = createdAt;
        Status = BankLoanPaymentScheduleStatus.Draft;
    }

    private BankLoanPaymentSchedule() : base(Guid.NewGuid()) { }

    public Guid FinancialBookId { get; private set; }
    public Guid BankLoanContractId { get; private set; }
    public int Version { get; private set; }
    public Guid? SupersedesScheduleId { get; private set; }
    public BankLoanPaymentScheduleStatus Status { get; private set; }
    public Guid CreatedBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public Guid? FinalizedBy { get; private set; }
    public DateTimeOffset? FinalizedAt { get; private set; }
    public IReadOnlyList<BankLoanPaymentScheduleLine> Installments => _installments.AsReadOnly();

    public static BankLoanPaymentSchedule Create(
        Guid id,
        BankLoanContract contract,
        int version,
        Guid? supersedesScheduleId,
        Guid createdBy,
        DateTimeOffset createdAt,
        IReadOnlyList<DateOnly> dueDates)
    {
        ArgumentNullException.ThrowIfNull(contract);
        ArgumentNullException.ThrowIfNull(dueDates);

        if (id == Guid.Empty || createdBy == Guid.Empty)
            throw new ArgumentException("Schedule and actor identifiers are required.");
        if (version < 1 || (version == 1 && supersedesScheduleId.HasValue) ||
            (version > 1 && !supersedesScheduleId.HasValue))
            throw new ArgumentException("Schedule version and superseded schedule are inconsistent.");
        if (supersedesScheduleId == id)
            throw new ArgumentException("A schedule cannot supersede itself.");
        if (dueDates.Count is < 1 or > MaxInstallments)
            throw new ArgumentOutOfRangeException(nameof(dueDates),
                $"A schedule must contain between 1 and {MaxInstallments} installments.");

        var calculations = contract.CalculateSchedule(dueDates);
        var schedule = new BankLoanPaymentSchedule(
            id, contract.FinancialBookId, contract.Id, version,
            supersedesScheduleId, createdBy, createdAt);

        foreach (var calculation in calculations)
        {
            schedule._installments.Add(new BankLoanPaymentScheduleLine(
                Guid.NewGuid(), schedule.Id, calculation.InstallmentNumber,
                calculation.DueDate, calculation.OpeningPrincipal.Amount,
                calculation.TotalPayment.Amount, calculation.PrincipalComponent.Amount,
                calculation.InterestComponent.Amount, calculation.ClosingPrincipal.Amount));
        }

        return schedule;
    }

    public void Finalize(Guid actorId, DateTimeOffset finalizedAt)
    {
        if (Status != BankLoanPaymentScheduleStatus.Draft)
            throw new DomainException("Only a draft bank loan payment schedule can be finalized.");
        if (actorId == Guid.Empty)
            throw new ArgumentException("Finalizing actor is required.", nameof(actorId));

        Status = BankLoanPaymentScheduleStatus.Finalized;
        FinalizedBy = actorId;
        FinalizedAt = finalizedAt;
    }

    public void MarkSuperseded()
    {
        if (Status != BankLoanPaymentScheduleStatus.Finalized)
            throw new DomainException("Only a finalized bank loan payment schedule can be superseded.");
        Status = BankLoanPaymentScheduleStatus.Superseded;
    }
}

/// <summary>One calculated installment with principal and interest kept separate.</summary>
public sealed class BankLoanPaymentScheduleLine : Entity
{
    private BankLoanPaymentScheduleLine() : base(Guid.NewGuid()) { }

    internal BankLoanPaymentScheduleLine(
        Guid id,
        Guid scheduleId,
        int installmentNumber,
        DateOnly dueDate,
        decimal openingPrincipalAmount,
        decimal totalPaymentAmount,
        decimal principalComponentAmount,
        decimal interestComponentAmount,
        decimal closingPrincipalAmount) : base(id)
    {
        ScheduleId = scheduleId;
        InstallmentNumber = installmentNumber;
        DueDate = dueDate;
        OpeningPrincipalAmount = openingPrincipalAmount;
        TotalPaymentAmount = totalPaymentAmount;
        PrincipalComponentAmount = principalComponentAmount;
        InterestComponentAmount = interestComponentAmount;
        ClosingPrincipalAmount = closingPrincipalAmount;
    }

    public Guid ScheduleId { get; private set; }
    public int InstallmentNumber { get; private set; }
    public DateOnly DueDate { get; private set; }
    public decimal OpeningPrincipalAmount { get; private set; }
    public decimal TotalPaymentAmount { get; private set; }
    public decimal PrincipalComponentAmount { get; private set; }
    public decimal InterestComponentAmount { get; private set; }
    public decimal ClosingPrincipalAmount { get; private set; }
}
