using System.Text.Json;
using Nexo.Domain.Common;

namespace Nexo.Domain.Service;

public enum IntakeFieldKind { Texto, Seleccion, Secreto, Numero, Fecha }
public enum IntakeFieldFormat { Mac, Ipv4, Imei }
public enum PowerAtIntake { Si, No, NoProbado }
public enum IntakePriority { Normal, Urgente }

public sealed class EquipmentType : Entity
{
    private EquipmentType() { }
    public void Configure(string name, bool active) { Name = name.Trim(); Active = active; }

    public Guid? CompanyId { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public string Icon { get; private set; } = "";
    public int Sort { get; private set; }
    public bool Active { get; private set; }
    public string BrandsJson { get; private set; } = "[]";
    public string AccessoriesJson { get; private set; } = "[]";
    public string DamageJson { get; private set; } = "[]";
    public string ProblemsJson { get; private set; } = "[]";
    public string? ModelPlaceholder { get; private set; }

    public static EquipmentType Create(Guid id, Guid? company, string code, string name, string icon, int sort,
        string[] brands, string[] accessories, string[] damage, string[] problems, string? placeholder) => new()
    {
        Id = id, CompanyId = company, Code = code, Name = name, Icon = icon, Sort = sort, Active = true,
        BrandsJson = JsonSerializer.Serialize(brands), AccessoriesJson = JsonSerializer.Serialize(accessories),
        DamageJson = JsonSerializer.Serialize(damage), ProblemsJson = JsonSerializer.Serialize(problems), ModelPlaceholder = placeholder,
    };
}

public sealed class EquipmentField : Entity
{
    private EquipmentField() { }
    public Guid EquipmentTypeId { get; private set; }
    public string Key { get; private set; } = "";
    public string Label { get; private set; } = "";
    public IntakeFieldKind Kind { get; private set; }
    public IntakeFieldFormat? Format { get; private set; }
    public string OptionsJson { get; private set; } = "[]";
    public string? Placeholder { get; private set; }
    public string? Help { get; private set; }
    public bool Required { get; private set; }
    public int Sort { get; private set; }

    public static EquipmentField Create(Guid id, Guid type, string key, string label, IntakeFieldKind kind, int sort,
        string[]? options = null, IntakeFieldFormat? format = null, string? help = null, string? placeholder = null,
        bool required = false) => new()
    {
        Id = id, EquipmentTypeId = type, Key = key, Label = label, Kind = kind, Sort = sort,
        OptionsJson = JsonSerializer.Serialize(options ?? []), Format = format, Help = help, Placeholder = placeholder, Required = required,
    };
}

/// <summary>Datos estructurados de la recepción. Las órdenes anteriores conservan el comprobante histórico.</summary>
public sealed class ServiceIntake : Entity, ITenantEntity
{
    private ServiceIntake() { }
    public Guid CompanyId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid EquipmentTypeId { get; private set; }
    public Guid SubmissionId { get; private set; }
    public PowerAtIntake Power { get; private set; }
    public IntakePriority Priority { get; private set; }
    public void Schedule(DateOnly? promise, IntakePriority? priority)
    {
        EstimatedDelivery = promise ?? EstimatedDelivery;
        Priority = priority ?? Priority;
    }

    public DateOnly EstimatedDelivery { get; private set; }
    public bool PaidInFull { get; private set; }
    public string AccessoriesJson { get; private set; } = "[]";
    public string DamageJson { get; private set; } = "[]";
    public string TrackingToken { get; private set; } = "";
    public string Terms { get; private set; } = "";

    public static ServiceIntake Create(ServiceOrder order, Guid type, Guid submission, PowerAtIntake power, IntakePriority priority,
        DateOnly delivery, bool paid, IReadOnlyList<string> accessories, IReadOnlyList<string> damage, string token, string terms) =>
        new() { CompanyId = order.CompanyId, OrderId = order.Id, EquipmentTypeId = type, SubmissionId = submission,
            Power = power, Priority = priority, EstimatedDelivery = delivery, PaidInFull = paid, TrackingToken = token,
            AccessoriesJson = JsonSerializer.Serialize(accessories), DamageJson = JsonSerializer.Serialize(damage), Terms = terms };
}

public sealed class ServiceEquipmentValue : Entity, ITenantEntity
{
    private ServiceEquipmentValue() { }
    public Guid CompanyId { get; private set; }
    public Guid OrderId { get; private set; }
    public string FieldKey { get; private set; } = "";
    public string Value { get; private set; } = "";

    public static ServiceEquipmentValue Create(ServiceOrder order, string key, string value) =>
        new() { CompanyId = order.CompanyId, OrderId = order.Id, FieldKey = key, Value = value };
}

public sealed class ServiceEquipmentSecret : Entity, ITenantEntity
{
    private ServiceEquipmentSecret() { }
    public Guid CompanyId { get; private set; }
    public Guid OrderId { get; private set; }
    public string FieldKey { get; private set; } = "";
    public string? Ciphertext { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ErasedAt { get; private set; }

    public static ServiceEquipmentSecret Create(ServiceOrder order, string key, string encrypted, DateTimeOffset now) =>
        new() { CompanyId = order.CompanyId, OrderId = order.Id, FieldKey = key, Ciphertext = encrypted, CreatedAt = now };

    public void Erase(DateTimeOffset now)
    {
        if (ErasedAt is not null) return;
        Ciphertext = null;
        ErasedAt = now;
    }
}

/// <summary>Archivo privado almacenado por empresa: en <see cref="Content"/> hasta que pasa a S3 y queda <see cref="StorageKey"/>. Los DTO de órdenes no contienen los bytes.</summary>
public sealed class ServiceIntakeImage : Entity, ITenantEntity
{
    private ServiceIntakeImage() { }
    public Guid CompanyId { get; private set; }
    public Guid OrderId { get; private set; }
    public string Label { get; private set; } = "";
    public int Sort { get; private set; }
    public bool IsSignature { get; private set; }
    public int Bytes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string Mime { get; private set; } = "";
    public byte[]? Content { get; private set; }
    public string? StorageKey { get; private set; }

    public static ServiceIntakeImage Create(ServiceOrder order, string label, int sort, bool signature,
        byte[] content, string mime, DateTimeOffset now) =>
        new() { CompanyId = order.CompanyId, OrderId = order.Id, Label = label, Sort = sort, IsSignature = signature,
            Bytes = content.Length, Content = content, Mime = mime, CreatedAt = now };
}

