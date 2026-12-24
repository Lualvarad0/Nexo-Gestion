using Nexo.Domain.Common;

namespace Nexo.Domain.Identity;

public enum MembershipStatus { Active, Inactive }

/// <summary>Relación usuario ↔ empresa ↔ rol ↔ sucursales. Un usuario puede pertenecer a varias empresas.</summary>
public sealed class CompanyMembership : TenantEntity
{
    private CompanyMembership() { }

    public Guid UserId { get; private set; }
    public CompanyRole Role { get; private set; }
    public MembershipStatus Status { get; private set; } = MembershipStatus.Active;
    public List<Guid> BranchIds { get; private set; } = [];
    public string? JobTitle { get; private set; }
    public DateTimeOffset? LastAccessAt { get; private set; }

    /// <summary>Responsable directo dentro de la empresa (organigrama).</summary>
    public Guid? SupervisorUserId { get; private set; }

    /// <summary>«Primeros pasos» del colaborador. Sin fecha de inicio para quien entró antes de que existieran.</summary>
    public DateTimeOffset? FirstStepsAt { get; private set; }
    public DateTimeOffset? FirstStepsHiddenAt { get; private set; }
    public DateTimeOffset? FirstStepsDoneAt { get; private set; }

    public void StartFirstSteps(DateTimeOffset now) => FirstStepsAt ??= now;
    public void HideFirstSteps(bool hidden, DateTimeOffset now) => FirstStepsHiddenAt = hidden ? now : null;
    public void CompleteFirstSteps(DateTimeOffset now) => FirstStepsDoneAt ??= now;

    public static CompanyMembership Create(Guid companyId, Guid userId, CompanyRole role, IEnumerable<Guid> branchIds, string? jobTitle = null)
    {
        var membership = new CompanyMembership
        {
            UserId = userId,
            Role = role,
            BranchIds = [.. branchIds.Distinct()],
            JobTitle = jobTitle,
        };
        membership.AssignCompany(companyId);
        return membership;
    }

    public bool IsActive => Status == MembershipStatus.Active && !IsDeleted;

    public void ChangeRole(CompanyRole role) => Role = role;

    public void Deactivate() => Status = MembershipStatus.Inactive;

    public void Reactivate() => Status = MembershipStatus.Active;

    public void RegisterAccess(DateTimeOffset at) => LastAccessAt = at;

    public void Assign(IEnumerable<Guid> branchIds, Guid? supervisorUserId, string? jobTitle)
    {
        BranchIds = [.. branchIds.Distinct()];
        SupervisorUserId = supervisorUserId == UserId ? null : supervisorUserId;
        JobTitle = string.IsNullOrWhiteSpace(jobTitle) ? null : jobTitle.Trim();
    }
}
