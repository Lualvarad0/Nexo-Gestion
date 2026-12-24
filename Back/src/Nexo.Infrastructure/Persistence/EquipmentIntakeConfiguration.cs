using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexo.Domain.Service;

namespace Nexo.Infrastructure.Persistence;

internal sealed class EquipmentTypeConfiguration : IEntityTypeConfiguration<EquipmentType>
{
    public void Configure(EntityTypeBuilder<EquipmentType> b)
    {
        b.ToTable("service_equipment_types");
        b.HasIndex(x => x.Code).IsUnique().HasFilter("company_id IS NULL");
        b.HasIndex(x => new { x.CompanyId, x.Code }).IsUnique();
        b.Property(x => x.Code).HasMaxLength(40);
        b.Property(x => x.Name).HasMaxLength(60);
        b.Property(x => x.Icon).HasMaxLength(40);
        b.Property(x => x.ModelPlaceholder).HasMaxLength(100);
        b.Property(x => x.BrandsJson).HasColumnType("jsonb");
        b.Property(x => x.AccessoriesJson).HasColumnType("jsonb");
        b.Property(x => x.DamageJson).HasColumnType("jsonb");
        b.Property(x => x.ProblemsJson).HasColumnType("jsonb");
        b.HasData(EquipmentDefaults.Types);
    }
}

internal sealed class EquipmentFieldConfiguration : IEntityTypeConfiguration<EquipmentField>
{
    public void Configure(EntityTypeBuilder<EquipmentField> b)
    {
        b.ToTable("service_equipment_fields");
        b.HasOne<EquipmentType>().WithMany().HasForeignKey(x => x.EquipmentTypeId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.EquipmentTypeId, x.Key }).IsUnique();
        b.Property(x => x.Key).HasMaxLength(48);
        b.Property(x => x.Label).HasMaxLength(120);
        b.Property(x => x.Help).HasMaxLength(240);
        b.Property(x => x.Placeholder).HasMaxLength(120);
        b.Property(x => x.OptionsJson).HasColumnType("jsonb");
        b.HasData(EquipmentDefaults.Fields);
    }
}

internal sealed class ServiceIntakeConfiguration : IEntityTypeConfiguration<ServiceIntake>
{
    public void Configure(EntityTypeBuilder<ServiceIntake> b)
    {
        b.ToTable("service_intakes");
        b.HasOne<ServiceOrder>().WithOne().HasForeignKey<ServiceIntake>(x => x.OrderId);
        b.HasOne<EquipmentType>().WithMany().HasForeignKey(x => x.EquipmentTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompanyId, x.SubmissionId }).IsUnique();
        b.HasIndex(x => x.TrackingToken).IsUnique();
        b.Property(x => x.TrackingToken).HasMaxLength(64);
        b.Property(x => x.Terms).HasMaxLength(4000);
        b.Property(x => x.AccessoriesJson).HasColumnType("jsonb");
        b.Property(x => x.DamageJson).HasColumnType("jsonb");
    }
}

internal sealed class ServiceEquipmentValueConfiguration : IEntityTypeConfiguration<ServiceEquipmentValue>
{
    public void Configure(EntityTypeBuilder<ServiceEquipmentValue> b)
    {
        b.ToTable("service_equipment_values");
        b.HasOne<ServiceOrder>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.OrderId, x.FieldKey }).IsUnique();
        b.Property(x => x.FieldKey).HasMaxLength(48);
        b.Property(x => x.Value).HasMaxLength(500);
    }
}

internal sealed class ServiceEquipmentSecretConfiguration : IEntityTypeConfiguration<ServiceEquipmentSecret>
{
    public void Configure(EntityTypeBuilder<ServiceEquipmentSecret> b)
    {
        b.ToTable("service_equipment_secrets");
        b.HasOne<ServiceOrder>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.OrderId, x.FieldKey }).IsUnique();
        b.Property(x => x.FieldKey).HasMaxLength(48);
    }
}

internal sealed class ServiceIntakeImageConfiguration : IEntityTypeConfiguration<ServiceIntakeImage>
{
    public void Configure(EntityTypeBuilder<ServiceIntakeImage> b)
    {
        b.ToTable("service_intake_images");
        b.HasOne<ServiceOrder>().WithMany().HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.OrderId, x.Sort }).IsUnique();
        b.Property(x => x.Label).HasMaxLength(40);
        b.Property(x => x.Mime).HasMaxLength(32);
        b.Property(x => x.StorageKey).HasMaxLength(200);
    }
}

internal static class EquipmentDefaults
{
    private static Guid TypeId(int number) => Guid.Parse($"e0000000-0000-4000-8000-{number:D12}");
    private static Guid FieldId(int type, int number) => Guid.Parse($"f0000000-0000-4000-8000-{type * 100 + number:D12}");

    public static readonly EquipmentType[] Types =
    [
        EquipmentType.Create(TypeId(1), null, "laptop", "Laptop", "laptop", 1,
            ["HP", "Dell", "Lenovo", "Asus", "Acer", "Apple"],
            ["Cargador", "Batería", "Funda o maletín", "Mouse"],
            ["Pantalla rota", "Rayones", "Golpes", "Teclas faltantes", "Bisagra dañada", "Tornillos faltantes", "Sello de garantía roto"],
            ["No enciende", "Lento", "Pantalla azul", "No carga", "Se calienta", "Teclado no responde", "Mantenimiento", "Formateo"], "Ej. ThinkPad T14"),
        EquipmentType.Create(TypeId(2), null, "escritorio", "Escritorio", "monitor", 2,
            ["Dell", "HP", "Lenovo", "Ensamblado"],
            ["Cable de poder", "Teclado", "Mouse", "Monitor", "Cable de video"],
            ["Golpes", "Rayones", "Puertos dañados", "Tapa faltante", "Sello de garantía roto"],
            ["No enciende", "Lento", "Se reinicia", "Sin video", "Ruido", "Mantenimiento", "Formateo"], "Ej. OptiPlex 7090"),
        EquipmentType.Create(TypeId(3), null, "impresora", "Impresora", "printer", 3,
            ["Epson", "HP", "Canon", "Brother"],
            ["Cable de poder", "Cable USB", "Cartuchos / tóner", "Bandeja"],
            ["Golpes", "Tapa rota", "Bandeja rota", "Derrame de tinta"],
            ["No imprime", "Atasco de papel", "Manchas", "No toma papel", "Error en pantalla", "Mantenimiento", "Recarga de tinta"], "Ej. EcoTank L3250"),
        EquipmentType.Create(TypeId(4), null, "router_red", "Router / red", "router", 4,
            ["TP-Link", "Huawei", "ZTE", "Mikrotik", "Ubiquiti", "Cisco", "Tenda"],
            ["Fuente de poder", "Cable de red", "Antenas", "Cable de fibra / patch cord", "Base o soporte"],
            ["Antena rota", "Puerto dañado", "Carcasa rota", "Quemado", "Sello de garantía roto"],
            ["Sin internet", "WiFi débil", "Se reinicia solo", "Luces apagadas", "No da IP", "Olvidó contraseña", "Configuración", "Actualizar firmware"], "Ej. Archer AX23"),
        EquipmentType.Create(TypeId(5), null, "ups", "UPS", "battery", 5,
            ["Forza", "APC", "CDP", "Tripp Lite"],
            ["Cable de poder", "Cable USB / datos", "Software"],
            ["Golpes", "Carcasa rota", "Quemado", "Batería hinchada"],
            ["No enciende", "No retiene carga", "Pita constantemente", "Cambio de batería"], "Ej. NT-1011"),
        EquipmentType.Create(TypeId(6), null, "celular", "Celular / tablet", "smartphone", 6,
            ["Samsung", "Apple", "Xiaomi", "Motorola", "Huawei"],
            ["Cargador", "Cable", "Funda", "Chip / SIM", "Memoria microSD", "Lápiz"],
            ["Pantalla rota", "Tapa rota", "Cámara rota", "Mojado", "Botones dañados"],
            ["Pantalla rota", "No carga", "Batería dura poco", "Mojado", "No enciende", "Liberación", "Software"], "Ej. Galaxy A55"),
        EquipmentType.Create(TypeId(7), null, "otro", "Otro", "box", 7,
            [],
            ["Cable de poder", "Control remoto", "Estuche"],
            ["Golpes", "Rayones", "Piezas faltantes"],
            ["No enciende", "Mantenimiento", "Revisión general"], "Modelo o referencia"),
    ];

    public static readonly EquipmentField[] Fields =
    [
        EquipmentField.Create(FieldId(1, 1), TypeId(1), "inicio", "Contraseña o PIN de inicio", IntakeFieldKind.Secreto, 1),
        EquipmentField.Create(FieldId(1, 2), TypeId(1), "respaldo", "Respaldo de información", IntakeFieldKind.Seleccion, 2, ["No", "Sí, todo", "Sí, solo documentos y fotos"], null, null, null),
        EquipmentField.Create(FieldId(1, 3), TypeId(1), "sistema", "Sistema operativo", IntakeFieldKind.Texto, 3),
        EquipmentField.Create(FieldId(2, 1), TypeId(2), "inicio", "Contraseña de inicio", IntakeFieldKind.Secreto, 1),
        EquipmentField.Create(FieldId(2, 2), TypeId(2), "respaldo", "Respaldo de información", IntakeFieldKind.Seleccion, 2, ["No", "Sí, todo", "Sí, solo documentos y fotos"], null, null, null),
        EquipmentField.Create(FieldId(2, 3), TypeId(2), "procesador", "Procesador / RAM", IntakeFieldKind.Texto, 3),
        EquipmentField.Create(FieldId(3, 1), TypeId(3), "paginas", "Contador de páginas", IntakeFieldKind.Numero, 1),
        EquipmentField.Create(FieldId(3, 2), TypeId(3), "tinta", "Sistema de tinta", IntakeFieldKind.Seleccion, 2, ["Cartucho", "Tanque de tinta (EcoTank)", "Tóner láser"], null, null, null),
        EquipmentField.Create(FieldId(3, 3), TypeId(3), "niveles", "Niveles de tinta al recibir", IntakeFieldKind.Texto, 3),
        EquipmentField.Create(FieldId(4, 1), TypeId(4), "subtipo", "Tipo de equipo de red", IntakeFieldKind.Seleccion, 1, ["Router WiFi", "Módem u ONT del proveedor", "Switch", "Access point", "Repetidor o extensor", "Mesh"], null, null, null),
        EquipmentField.Create(FieldId(4, 2), TypeId(4), "isp", "Proveedor de internet", IntakeFieldKind.Seleccion, 2, ["No aplica o propio", "CNT", "Netlife", "Claro", "Xtrim", "Puntonet", "Otro"], null, null, null),
        EquipmentField.Create(FieldId(4, 3), TypeId(4), "conexion", "Tipo de conexión", IntakeFieldKind.Seleccion, 3, ["Fibra óptica", "Cable coaxial", "ADSL", "Antena o inalámbrico", "Solo red local"], null, null, null),
        EquipmentField.Create(FieldId(4, 4), TypeId(4), "mac", "Dirección MAC", IntakeFieldKind.Texto, 4, null, IntakeFieldFormat.Mac, null, "AA:BB:CC:DD:EE:FF"),
        EquipmentField.Create(FieldId(4, 5), TypeId(4), "ipv4", "IP de administración", IntakeFieldKind.Texto, 5, null, IntakeFieldFormat.Ipv4, null, "192.168.1.1"),
        EquipmentField.Create(FieldId(4, 6), TypeId(4), "admin", "Usuario y clave de administración", IntakeFieldKind.Secreto, 6),
        EquipmentField.Create(FieldId(4, 7), TypeId(4), "ssid", "Nombre de la red WiFi / SSID", IntakeFieldKind.Texto, 7),
        EquipmentField.Create(FieldId(4, 8), TypeId(4), "wifi", "Clave del WiFi", IntakeFieldKind.Secreto, 8),
        EquipmentField.Create(FieldId(4, 9), TypeId(4), "luces", "Luces al recibirlo", IntakeFieldKind.Seleccion, 9, ["No se probó", "Todas apagadas", "Solo luz de encendido", "Encendido + WAN o Internet", "Todas normales", "Parpadeo anormal o luz roja"], null, null, null),
        EquipmentField.Create(FieldId(4, 10), TypeId(4), "conservar", "¿Conservar la configuración actual?", IntakeFieldKind.Seleccion, 10, ["Sí, no borrar nada", "Se puede restablecer de fábrica"], null, null, null),
        EquipmentField.Create(FieldId(5, 1), TypeId(5), "va", "Capacidad en VA", IntakeFieldKind.Texto, 1),
        EquipmentField.Create(FieldId(5, 2), TypeId(5), "bateria", "Batería", IntakeFieldKind.Seleccion, 2, ["Original", "Reemplazada antes", "No se sabe"], null, null, null),
        EquipmentField.Create(FieldId(6, 1), TypeId(6), "imei", "IMEI", IntakeFieldKind.Texto, 1, null, IntakeFieldFormat.Imei, "Marca *#06# para verlo", null),
        EquipmentField.Create(FieldId(6, 2), TypeId(6), "pin", "PIN o patrón de desbloqueo", IntakeFieldKind.Secreto, 2),
        EquipmentField.Create(FieldId(6, 3), TypeId(6), "cuenta", "Cuenta Google / iCloud", IntakeFieldKind.Seleccion, 3, ["No sé", "Sí, el cliente conoce la clave", "Bloqueada u olvidada"], null, null, null),
        EquipmentField.Create(FieldId(7, 1), TypeId(7), "descripcion", "Describe el equipo", IntakeFieldKind.Texto, 1),
    ];
}

