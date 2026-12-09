using Nexo.Domain.Common;

namespace Nexo.Domain.Team;

/// <summary>Equipo de trabajo: pertenece a una sucursal y tiene un supervisor. Una persona puede estar en varios equipos.</summary>
public sealed class WorkTeam : TenantEntity
{
    private readonly List<WorkTeamMember> _members = [];

    private WorkTeam() { }

    public string Name { get; private set; } = "";
    public Guid BranchId { get; private set; }
    public Guid SupervisorUserId { get; private set; }
    public IReadOnlyList<WorkTeamMember> Members => _members;

    public static Result<WorkTeam> Create(Guid companyId, string name, Guid branchId, Guid supervisor, IEnumerable<Guid> members)
    {
        var team = new WorkTeam();
        team.AssignCompany(companyId);
        var updated = team.Update(name, branchId, supervisor, members);
        return updated.IsFailure ? updated.Error! : team;
    }

    public Result Update(string name, Guid branchId, Guid supervisor, IEnumerable<Guid> members)
    {
        if (string.IsNullOrWhiteSpace(name)) return Error.Validation("team.name_required", "Escribe el nombre del equipo.");
        Name = name.Trim();
        BranchId = branchId;
        SupervisorUserId = supervisor;
        var ids = members.Distinct().ToHashSet();
        _members.RemoveAll(m => !ids.Contains(m.UserId));
        foreach (var id in ids.Where(id => _members.All(m => m.UserId != id))) _members.Add(new WorkTeamMember(CompanyId, id));
        return Result.Success();
    }
}

public sealed class WorkTeamMember : Entity, ITenantEntity
{
    private WorkTeamMember() { }

    internal WorkTeamMember(Guid companyId, Guid userId)
    {
        CompanyId = companyId;
        UserId = userId;
    }

    public Guid CompanyId { get; private set; }
    public Guid UserId { get; private set; }
}
