using Nexo.Domain.Common;

namespace Nexo.Domain.Platform;

/// <summary>
/// «Primeros pasos» de una empresa. Solo existe para las que se activaron con el primer ingreso guiado. Aquí va lo que no se
/// puede deducir de los datos: qué se revisó, si se ocultó la lista y cuándo se completó.
/// </summary>
public sealed class CompanyOnboarding : TenantEntity
{
    private CompanyOnboarding() { }

    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? CompanyReviewedAt { get; private set; }
    public DateTimeOffset? DocumentsReviewedAt { get; private set; }
    public DateTimeOffset? WhatsAppConnectedAt { get; private set; }
    public DateTimeOffset? HiddenAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }

    public static CompanyOnboarding Start(Guid company, DateTimeOffset now)
    {
        var row = new CompanyOnboarding { StartedAt = now };
        row.AssignCompany(company);
        return row;
    }

    public void ReviewCompany(DateTimeOffset now) => CompanyReviewedAt ??= now;
    public void ReviewDocuments(DateTimeOffset now) => DocumentsReviewedAt ??= now;
    public void ConnectWhatsApp(DateTimeOffset now) => WhatsAppConnectedAt ??= now;
    public void Hide(bool hidden, DateTimeOffset now) => HiddenAt = hidden ? now : null;
    public void Complete(DateTimeOffset now) => CompletedAt ??= now;
}
