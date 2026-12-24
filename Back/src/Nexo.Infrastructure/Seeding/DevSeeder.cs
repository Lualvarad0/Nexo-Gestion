using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexo.Application.Common;
using Nexo.Domain.Catalog;
using Nexo.Domain.Common;
using Nexo.Domain.Customers;
using Nexo.Domain.Identity;
using Nexo.Domain.Platform;
using Nexo.Domain.Service;
using Nexo.Domain.Tools;
using Nexo.Infrastructure.Identity;
using Nexo.Infrastructure.Persistence;

namespace Nexo.Infrastructure.Seeding;

public sealed class SeedOptions
{
    public const string Section = "Seed";

    public bool Enabled { get; set; }

    /// <summary>Contraseña común de los usuarios de ejemplo. Solo en user-secrets o variable <c>Seed__Password</c>.</summary>
    public string Password { get; set; } = "";
}

/// <summary>
/// Datos de ejemplo tomados del prototipo (TecnoSur, Climatec Andina y el resto de espacios de la plataforma).
/// Solo corre si <c>Seed:Enabled</c> es true y la base no tiene empresas.
/// </summary>
public sealed partial class DevSeeder(
    ISystemDbContext systemDb, UserManager<AppUser> userManager, IOptions<SeedOptions> options, ILogger<DevSeeder> logger, Nexo.Application.Service.IIntakeCryptography crypto)
{
    private static readonly TimeSpan Ecuador = TimeSpan.FromHours(-5);

    /// <summary>Fecha de alta que el seed pone a todas sus cuentas de ejemplo; sirve para reconocerlas en una base pública.</summary>
    public static DateTimeOffset DemoAccountsCreatedAt => At("01/01/2025 09:00");
    private readonly NexoDbContext _db = (NexoDbContext)systemDb;
    private readonly Dictionary<string, AppUser> _users = new(StringComparer.OrdinalIgnoreCase);

    public async Task SeedAsync(CancellationToken ct, bool development)
    {
        if (!options.Value.Enabled) return;
        if (await _db.Companies.AnyAsync(ct))
        {
            await SeedMissingStockAsync(ct);
            await SeedMissingCustomerDataAsync(ct);
            await SeedMissingPurchasingAsync(ct);
            await SeedMissingSalesAsync(ct);
            await SeedMissingVisitsAsync(ct);
            await SeedMissingCalendarAsync(ct);
            await SeedMissingTeamsAsync(ct);
            await SeedMissingSettingsAsync(development, ct);
            await SeedMissingInventoryAsync(ct);
            if (development)
            {
                await SeedCrossRoleHomeAsync(ct);
                await CompleteDemoQuotes(ct);
            }
            return;
        }
        if (string.IsNullOrWhiteSpace(options.Value.Password))
            throw new InvalidOperationException("Falta Seed:Password (user-secrets o variable Seed__Password) para crear los usuarios de ejemplo.");

        var andres = await UserAsync("andres@nexogestion.app", "Andrés Villacís", platformAdmin: true);
        var sofia = await UserAsync("sofia.ortega@nexogestion.app", "Sofía Ortega", platformAdmin: true);

        var tecnosur = await TecnoSurAsync(ct);
        var climatec = await ClimatecAsync(ct);
        var others = new Dictionary<string, Company>
        {
            ["ferrocentro"] = await SimpleCompanyAsync("Ferrocentro", "Ferrocentro del Pacífico S.A.", "ws-ferrocentro", "Mónica Salazar",
                "msalazar@ferrocentro.com.ec", "Ecuador", "19/01/2026", CompanyStatus.Active, InvitationStatus.Accepted, ct),
            ["visionclara"] = await SimpleCompanyAsync("Óptica Visión Clara", "Visión Clara Ópticas S.A.S.", "ws-visionclara", "Diego Rosales",
                "drosales@visionclara.ec", "Ecuador", "07/05/2026", CompanyStatus.Suspended, InvitationStatus.Accepted, ct),
            ["agromarket"] = await SimpleCompanyAsync("AgroMarket Daule", "AgroMarket Daule S.A.", "ws-agromarket", "Patricia León",
                "pleon@agromarketdaule.ec", "Ecuador", "24/11/2026", CompanyStatus.Pending, InvitationStatus.Pending, ct, "30/11/2026 16:40"),
            ["celupro"] = await SimpleCompanyAsync("CeluPro Manta", "CeluPro Comercial Cía. Ltda.", "ws-celupro", "Luis Zambrano",
                "lzambrano@celupro.ec", "Ecuador", "10/10/2026", CompanyStatus.Active, InvitationStatus.Accepted, ct),
            ["impresur"] = await SimpleCompanyAsync("ImpreSur Lima", "ImpreSur Perú S.A.C.", "ws-impresur", "Rocío Huamán",
                "rhuaman@impresur.pe", "Perú", "28/11/2026", CompanyStatus.Pending, InvitationStatus.Expired, ct),
        };

        PlatformAudit("28/11/2026 10:12", andres, AuditCategory.Administrative, others["impresur"],
            "Creó el espacio ws-impresur y envió invitación a rhuaman@impresur.pe");
        PlatformAudit("24/11/2026 16:40", andres, AuditCategory.Administrative, others["agromarket"], "Creó el espacio ws-agromarket");
        PlatformAudit("20/11/2026 09:05", andres, AuditCategory.Suspension, others["visionclara"],
            "Suspendió ws-visionclara · Motivo: falta de pago de 2 meses");
        PlatformAudit("12/11/2026 11:30", sofia, AuditCategory.SupportAccess, tecnosur,
            "Acceso de soporte a ws-tecnosur (30 min) · Motivo: error al importar inventario, ticket #4821");
        PlatformAudit("10/10/2026 15:22", andres, AuditCategory.Administrative, others["celupro"], "Creó el espacio ws-celupro");
        PlatformAudit("03/09/2026 08:47", sofia, AuditCategory.Reactivation, others["ferrocentro"],
            "Volvió a activar ws-ferrocentro tras regularizar pago");
        _ = climatec;

        await _db.SaveChangesAsync(ct);
        await SeedMissingSettingsAsync(development, ct);
        await SeedMissingInventoryAsync(ct);
        if (development)
        {
            await SeedCrossRoleHomeAsync(ct);
            await CompleteDemoQuotes(ct);
        }
        LogSeeded(_users.Count);
    }

    // ---------------------------------------------------------------- TecnoSur

    private async Task CompleteDemoQuotes(CancellationToken ct)
    {
        var company = await _db.Companies.SingleOrDefaultAsync(c => c.Slug == "ws-tecnosur", ct);
        if (company is null) return;
        var demo = _db.ServiceOrders.Where(o => o.CompanyId == company.Id);
        if (!await demo.AnyAsync(o => o.SerialNumber == "DEMO-CLAVE", ct) &&
            await demo.Where(o => o.Number == 1044 || o.Number == 1036).OrderByDescending(o => o.Number).FirstOrDefaultAsync(ct) is { } sample)
        {
            var now = DateTimeOffset.UtcNow;
            var device = ServiceOrder.Receive(company.Id, await demo.MaxAsync(o => o.Number, ct) + 1,
                sample.CustomerId, null, "Laptop", "Asus", "ZenBook", "DEMO-CLAVE", "Cargador", "Bueno",
                "Revisión del teclado", sample.TechnicianUserId, sample.ReceivedByUserId, now);
            _db.ServiceOrders.Add(device);
            _db.ServiceEquipmentSecrets.Add(ServiceEquipmentSecret.Create(device, "pin",
                crypto.Encrypt(company.Id, device.Id, "pin", Guid.NewGuid().ToString("N")[..8]), now));
            await _db.SaveChangesAsync(ct);
        }
        var orders = await _db.ServiceOrders.Include(o => o.Parts).Where(o => o.CompanyId == company.Id &&
            o.Status == ServiceOrderStatus.PendingApproval && o.QuoteHistoryJson == null).ToListAsync(ct);
        foreach (var order in orders)
        {
            if (order.Parts.Count == 0)
                order.AddBudgetLine(Nexo.Domain.Inventory.OrderMaterial.BudgetLine(company.Id, order.Id, true,
                    "Diagnóstico y revisión técnica", 1, order.ServiceCost > 0 ? order.ServiceCost : order.ReviewFee is > 0 ? order.ReviewFee.Value : 25m));
            var before = order.CaptureBoardState();
            order.SendQuote(company.ReadTechnicalPreferences().ServiceVat ?? 15m, before.QuoteDetail ?? "", before.QuoteSentAt ?? order.StateSince);
            if (before.QuoteState is "Aprobado" or "Rechazado")
                order.DecideBoardQuote(before.QuoteState == "Aprobado", before.QuoteAnsweredAt ?? order.StateSince);
        }
        await _db.SaveChangesAsync(ct);
    }

    private async Task<Company> TecnoSurAsync(CancellationToken ct)
    {
        var company = NewCompany("TecnoSur", "TecnoSur Soluciones S.A.", "ws-tecnosur", "Carla Mendoza", "carla.mendoza@tecnosur.ec",
            "Ecuador", "14/03/2025", CompanyStatus.Active);
        company.SetProfile("0992847561001", "Guayaquil", "04 268 4410", "TS", "#0F766E");

        var gye = AddBranch(company, "Matriz Guayaquil", "gye", "Guayaquil");
        var sam = AddBranch(company, "Sucursal Samborondón", "sam", "Samborondón");
        var dau = AddBranch(company, "Sucursal Daule", "dau", "Daule");
        AddLocation(company, gye, "Bodega Central", "b-central", LocationType.Warehouse);
        AddLocation(company, gye, "Tienda Centro", "t-centro", LocationType.Store);
        AddLocation(company, sam, "Tienda Samborondón", "t-sam", LocationType.Store);
        AddLocation(company, sam, "Bodega Samborondón", "b-sam", LocationType.Warehouse);
        AddLocation(company, dau, "Tienda Daule", "t-dau", LocationType.Store);
        var branches = new Dictionary<string, Guid> { ["gye"] = gye.Id, ["sam"] = sam.Id, ["dau"] = dau.Id };

        (string Email, string Name, CompanyRole Role, string[] Branches, bool Active)[] team =
        [
            ("hmendoza@tecnosur.ec", "Hernán Mendoza", CompanyRole.CompanyOwner, ["gye", "sam", "dau"], true),
            ("carla.mendoza@tecnosur.ec", "Carla Mendoza", CompanyRole.GeneralManager, ["gye", "sam", "dau"], true),
            ("respinoza@tecnosur.ec", "Ricardo Espinoza", CompanyRole.CompanyAdmin, ["gye"], true),
            ("dtorres@tecnosur.ec", "Daniela Torres", CompanyRole.Supervisor, ["gye"], true),
            ("kjaramillo@tecnosur.ec", "Kevin Jaramillo", CompanyRole.Sales, ["gye"], true),
            ("gsuarez@tecnosur.ec", "Gabriela Suárez", CompanyRole.Sales, ["sam"], true),
            ("lchiriboga@tecnosur.ec", "Luis Chiriboga", CompanyRole.Supervisor, ["gye", "dau"], true),
            ("mvelez@tecnosur.ec", "Marco Vélez", CompanyRole.Technician, ["gye"], true),
            ("abajana@tecnosur.ec", "Andrea Bajaña", CompanyRole.Technician, ["gye", "dau"], true),
            ("balvarado@tecnosur.ec", "Byron Alvarado", CompanyRole.FieldStaff, ["dau", "gye"], true),
            ("ploor@tecnosur.ec", "Pedro Loor", CompanyRole.Inventory, ["gye", "sam"], true),
            ("sfranco@tecnosur.ec", "Silvia Franco", CompanyRole.ReadOnly, ["gye"], true),
            ("jcevallos@tecnosur.ec", "Jorge Cevallos", CompanyRole.Sales, ["sam"], false),
        ];
        foreach (var member in team)
            await AddMemberAsync(company, member.Email, member.Name, member.Role, member.Branches.Select(b => branches[b]), member.Active);

        OwnerInvitation(company, "hmendoza@tecnosur.ec", "Hernán Mendoza", "14/03/2025 09:00", InvitationStatus.Accepted);
        MemberInvitation(company, "jcastillo@tecnosur.ec", "Jaime Castillo", CompanyRole.Technician, [dau.Id], "27/11/2026 10:00", InvitationStatus.Pending);
        MemberInvitation(company, "nmora@tecnosur.ec", "Nathaly Mora", CompanyRole.Sales, [sam.Id], "10/11/2026 10:00", InvitationStatus.Expired);
        MemberInvitation(company, "practicante@tecnosur.ec", "Practicante", CompanyRole.ReadOnly, [gye.Id], "05/10/2026 10:00", InvitationStatus.Revoked);
        MemberInvitation(company, "gsuarez@tecnosur.ec", "Gabriela Suárez", CompanyRole.Sales, [sam.Id], "02/09/2026 10:00", InvitationStatus.Accepted);

        var products = AddProducts(company,
        [
            ("LEN-E14G5", "Laptop Lenovo ThinkPad E14 G5", "Laptops", "Intcomex Ecuador", 612m, 849m, null, true, 4),
            ("EPS-L3250", "Impresora Epson EcoTank L3250", "Impresoras", "Tecnomega", 158m, 215m, 229m, true, 5),
            ("TPL-C6", "Router TP-Link Archer C6", "Redes", "Distribuidora Maxtel", 34m, 54m, null, false, 10),
            ("SAM-S24C", "Monitor Samsung 24\" FHD", "Monitores", "Grupo Cartimex", 96m, 139m, null, true, 4),
            ("KNG-A400-480", "Disco SSD Kingston 480 GB", "Repuestos", "Intcomex Ecuador", 24m, 39m, null, false, 15),
            ("KNG-D4-8G", "Memoria RAM DDR4 8 GB", "Repuestos", "Intcomex Ecuador", 17m, 29m, null, false, 15),
            ("LOG-M170", "Mouse inalámbrico Logitech M170", "Accesorios", "Tecnomega", 7.5m, 14m, null, false, 20),
            ("FRZ-NT751", "UPS Forza 750 VA", "Accesorios", "Grupo Cartimex", 48m, 72m, null, true, 4),
            ("TPL-SG108", "Switch TP-Link 8 puertos Gigabit", "Redes", "Distribuidora Maxtel", 19m, 31m, null, false, 8),
            ("GEN-CHG-90W", "Cargador universal para laptop 90 W", "Repuestos", "Tecnomega", 11m, 22m, null, false, 10),
        ]);

        var customers = AddCustomers(company,
        [
            ("c1", "Unidad Educativa San Gabriel", "0991234567001", PersonType.Legal, "Guayaquil", "Av. Juan Tanca Marengo km 2.5", "04 229 1100", "compras@sangabriel.edu.ec", "Lcda. Martha Cedeño"),
            ("c2", "Distribuidora El Ahorro", "0992765432001", PersonType.Legal, "Daule", "Vía a Daule km 26, junto a gasolinera", "04 279 5521", "fruiz@elahorro.ec", "Ing. Fabián Ruiz"),
            ("c3", "José Luis Macías", "0923456781", PersonType.Natural, "Guayaquil", "Cdla. Alborada 7ma etapa, Mz 12 V 4", "0991 234 567", "jlmacias@gmail.com", null),
            ("c4", "Clínica Santa Lucía", "0990012345001", PersonType.Legal, "Samborondón", "Km 1.5 vía Samborondón, Edif. Medical Center", "04 500 8800", "sistemas@santalucia.med.ec", "Dr. Ernesto Vera"),
            ("c5", "Ferretería Hnos. Pincay", "0912345670001", PersonType.Natural, "Daule", "Calle Pedro Carbo y Bolívar", "0987 654 321", "ferrepincay@hotmail.com", "Wilson Pincay"),
            ("c6", "Estudio Jurídico Alarcón & Asociados", "0992233445001", PersonType.Legal, "Guayaquil", "Av. 9 de Octubre 1520, piso 6", "04 256 7788", "administracion@alarconabogados.ec", "Ab. Rosa Alarcón"),
            ("c7", "María Fernanda Quimí", "0934567812", PersonType.Natural, "Daule", "Recinto Los Lojas, vía principal", "0968 112 233", "mfquimi@outlook.com", null),
            ("c8", "Comercial Megaredes", "0991998877001", PersonType.Legal, "Guayaquil", "Cdla. Kennedy Norte, Av. Miguel H. Alcívar", "04 268 3030", "pcastro@megaredes.ec", "Ing. Paola Castro"),
        ]);

        var requirements = AddRequirements(company,
        [
            (DeliveryRequirement.RepairCompletedKey, "Reparación completada", "El técnico registró el trabajo realizado."),
            ("final-check", "Revisión final realizada", "Prueba de funcionamiento con el cliente o supervisor."),
            ("accessories-verified", "Accesorios verificados", "Se devuelven los accesorios registrados al ingreso."),
            ("payment-confirmed", "Pago confirmado o autorización registrada", "Saldo en cero o autorización del supervisor."),
            ("customer-consent", "Conformidad del cliente", "Nombre y cédula de quien retira."),
        ]);

        AddOrder(company, requirements, 1042, customers["c3"], "Laptop", "HP", "Pavilion 15-eg", "5CG2341KQ7", "Cargador original",
            "Rayones en tapa, bisagra izquierda floja", "No enciende después de una subida de voltaje", "01/12/2026 09:15", "Kevin Jaramillo",
            "Marco Vélez", ServiceOrderStatus.Received, "", "", 0m, [],
            [("01/12/2026 09:15", "Kevin Jaramillo", "Cliente indica que olía a quemado.")], ["ingreso-frontal.jpg", "ingreso-tapa.jpg"], [], []);
        AddOrder(company, requirements, 1039, customers["c1"], "Impresora", "Epson", "L3250", "X8YT001877", "Cable USB", "Buen estado",
            "Imprime con franjas y no reconoce tinta negra", "28/11/2026 15:40", "Daniela Torres", "Andrea Bajaña",
            ServiceOrderStatus.Diagnosing, "", "", 0m, ["29/11/2026 08:30"],
            [("28/11/2026 15:40", "Daniela Torres", "Ingresa por garantía de venta 001-002-000004102.")], [], [], []);
        AddOrder(company, requirements, 1036, customers["c4"], "Computadora de escritorio", "Dell", "OptiPlex 3080", "7HQ2B83", "Ninguno",
            "Polvo excesivo", "Lentitud extrema y reinicios", "26/11/2026 11:00", "Gabriela Suárez", "Marco Vélez",
            ServiceOrderStatus.PendingApproval,
            "Disco duro con sectores dañados (SMART 68%). Se recomienda reemplazo por SSD 480 GB y limpieza interna.", "", 64m,
            ["26/11/2026 14:00", "27/11/2026 10:20"],
            [("27/11/2026 10:20", "Marco Vélez", "Presupuesto enviado al cliente: $64,00 (SSD + mano de obra).")], ["smart-report.pdf"],
            [(products["KNG-A400-480"], 1)], []);
        AddOrder(company, requirements, 1033, customers["c2"], "Laptop", "Lenovo", "ThinkPad E14", "PF3J9K2M", "Cargador, funda",
            "Teclado con desgaste", "Pantalla parpadea", "24/11/2026 09:30", "Kevin Jaramillo", "Andrea Bajaña", ServiceOrderStatus.Repairing,
            "Cable flex de pantalla dañado.", "Reemplazo de cable flex en curso.", 85m,
            ["24/11/2026 15:00", "25/11/2026 11:00", "25/11/2026 16:00"],
            [("25/11/2026 16:00", "Andrea Bajaña", "Cliente aprobó por WhatsApp. Repuesto pedido a Intcomex."),
             ("29/11/2026 09:10", "Andrea Bajaña", "Llegó repuesto. Inicio reparación.")], ["aprobacion-cliente.png"], [], []);
        AddOrder(company, requirements, 1030, customers["c5"], "UPS", "Forza", "NT-751", "FZ75-18877", "Ninguno", "Carcasa intacta",
            "No retiene carga", "20/11/2026 10:00", "Byron Alvarado", "Marco Vélez", ServiceOrderStatus.ReadyForDelivery,
            "Batería sulfatada.", "Reemplazo de batería 12V 7Ah. Prueba de autonomía 14 min OK.", 38m,
            ["21/11/2026 09:00", "21/11/2026 17:00", "22/11/2026 12:00", "28/11/2026 17:20"],
            [("28/11/2026 17:20", "Marco Vélez", "Reparación completada y probada.")], ["prueba-autonomia.jpg"], [], ["final-check"]);
        AddOrder(company, requirements, 1027, customers["c1"], "Proyector", "Epson", "PowerLite W49", "X4MK220031",
            "Control remoto, cable HDMI", "Buen estado", "Imagen amarillenta", "14/11/2026 08:40", "Daniela Torres", "Andrea Bajaña",
            ServiceOrderStatus.Delivered, "Filtro saturado y panel LCD con polvo.", "Limpieza óptica y cambio de filtro.", 45m,
            ["15/11/2026 09:00", "15/11/2026 15:00", "17/11/2026 10:00", "20/11/2026 16:00", "21/11/2026 16:00"], [], [], [], []);
        AddOrder(company, requirements, 1025, customers["c8"], "Switch", "Cisco", "SG110-24", "PSZ2118L0BB", "Ninguno", "Buen estado",
            "Puertos 12–16 sin enlace", "12/11/2026 10:30", "Kevin Jaramillo", "Marco Vélez", ServiceOrderStatus.ReadyForDelivery,
            "Falla de PHY en bloque de puertos.", "Sin reparación posible a nivel de componente; se emite informe técnico.", 15m,
            ["13/11/2026 09:00", "14/11/2026 10:00", "15/11/2026 10:00", "19/11/2026 11:00"], [], ["informe-tecnico.pdf"], [], []);

        SeedTecnoSurStock(company, products);
        SeedPurchasing(company, products, customers.Values);
        SeedSales(company, products, customers.Values);
        SeedVisits(company, customers.Values);
        SeedCalendar(company, customers.Values, [gye, sam, dau]);
        SeedTeams(company, [gye, sam, dau], [.. _db.Memberships.Local.Where(m => m.CompanyId == company.Id)]);

        AddTool(company, "HT-001", "Multímetro Fluke 117", "Medición", ToolStatus.Assigned, "Tienda Centro", "Marco Vélez", "02/09/2026", null,
            ["02/09/2026 · Asignada a Marco Vélez", "15/06/2026 · Calibración anual (Metrolab)"]);
        AddTool(company, "HT-002", "Estación de soldadura Hakko FX-888D", "Soldadura", ToolStatus.Available, "Bodega Central", null, null, null,
            ["20/11/2026 · Devuelta por Andrea Bajaña", "10/11/2026 · Cambio de punta"]);
        AddTool(company, "HT-003", "Certificador de red Fluke LinkIQ", "Redes", ToolStatus.InField, "Daule (vehículo 2)", "Byron Alvarado",
            "25/11/2026", "05/12/2026", ["25/11/2026 · Trasladada a Daule con Byron Alvarado"]);
        AddTool(company, "HT-004", "Kit destornilladores iFixit Pro Tech", "Herramienta manual", ToolStatus.Assigned, "Tienda Centro",
            "Andrea Bajaña", "01/10/2026", null, ["01/10/2026 · Asignada a Andrea Bajaña"]);
        AddTool(company, "HT-005", "Laptop de diagnóstico Dell Latitude", "Equipo de cómputo", ToolStatus.Maintenance, "Servicio técnico",
            "Luis Chiriboga", null, "03/12/2026", ["29/11/2026 · Mantenimiento: cambio de batería", "02/02/2026 · Ingreso al inventario interno"]);
        AddTool(company, "HT-006", "Ponchadora y probador RJ45", "Redes", ToolStatus.Overdue, "Daule", "Byron Alvarado", "03/11/2026",
            "24/11/2026", ["03/11/2026 · Asignada para instalación en El Ahorro"]);

        await _db.SaveChangesAsync(ct);
        return company;
    }

    // ---------------------------------------------------------------- Climatec Andina

    private async Task<Company> ClimatecAsync(CancellationToken ct)
    {
        var company = NewCompany("Climatec Andina", "Climatec Andina Cía. Ltda.", "ws-climatec", "Jorge Paredes", "jparedes@climatec.ec",
            "Ecuador", "02/08/2025", CompanyStatus.Active);
        company.SetProfile("1792233445001", "Quito", "02 245 9900", "CA", "#B45309");

        var uio = AddBranch(company, "Matriz Quito", "uio", "Quito");
        var cue = AddBranch(company, "Sucursal Cuenca", "cue", "Cuenca");
        AddLocation(company, uio, "Bodega Carcelén", "b-uio", LocationType.Warehouse);
        AddLocation(company, uio, "Showroom La Carolina", "t-uio", LocationType.Store);
        AddLocation(company, cue, "Tienda Cuenca", "t-cue", LocationType.Store);

        await AddMemberAsync(company, "jparedes@climatec.ec", "Jorge Paredes", CompanyRole.CompanyOwner, [uio.Id, cue.Id], true);
        await AddMemberAsync(company, "carla.mendoza@tecnosur.ec", "Carla Mendoza", CompanyRole.Supervisor, [cue.Id], true);
        await AddMemberAsync(company, "eguaman@climatec.ec", "Esteban Guamán", CompanyRole.Technician, [cue.Id], true);
        await AddMemberAsync(company, "vpillajo@climatec.ec", "Verónica Pillajo", CompanyRole.Sales, [uio.Id], true);
        OwnerInvitation(company, "jparedes@climatec.ec", "Jorge Paredes", "02/08/2025 09:00", InvitationStatus.Accepted);

        var products = AddProducts(company,
        [
            ("LG-S12ET", "Aire split LG Inverter 12.000 BTU", "Aires acondicionados", "LG Electronics Ecuador", 410m, 569m, null, true, 5),
            ("LG-S18ET", "Aire split LG Inverter 18.000 BTU", "Aires acondicionados", "LG Electronics Ecuador", 560m, 769m, null, true, 3),
            ("R410A-11", "Gas refrigerante R410A 11,3 kg", "Refrigerantes", "Refriandes", 68m, 95m, null, false, 6),
            ("CAP-355", "Capacitor dual 35+5 µF", "Repuestos", "Frío Total", 6m, 12m, null, false, 20),
            ("LG-S24ET", "Aire split LG Inverter 24.000 BTU", "Aires acondicionados", "LG Electronics Ecuador", 720m, 989m, null, true, 2),
            ("R32-9", "Gas refrigerante R32 9,5 kg", "Refrigerantes", "Refriandes", 74m, 104m, null, false, 6),
            ("TUB-CU-14", "Tubería de cobre 1/4\" rollo 15 m", "Repuestos", "Frío Total", 38m, 59m, null, false, 10),
            ("BOM-COND", "Bomba de condensado Aspen Mini", "Repuestos", "Frío Total", 52m, 84m, null, false, 4),
            ("SOP-COND", "Soporte metálico para condensadora", "Repuestos", "Frío Total", 14m, 25m, null, false, 10),
            ("TER-HON", "Termostato digital Honeywell T4", "Repuestos", "Refriandes", 41m, 68m, null, false, 5),
        ]);

        var customers = AddCustomers(company,
        [
            ("k1", "Hotel Mirador del Valle", "1791122334001", PersonType.Legal, "Quito", "Av. Interoceánica km 12", "02 289 4400", "mantenimiento@miradordelvalle.ec", "Ing. Carolina Vaca"),
            ("k2", "Clima Express Cuenca", "0190011223001", PersonType.Legal, "Cuenca", "Av. España y Huayna Cápac", "07 282 1100", "ventas@climaexpress.ec", "Sr. Marco Pesántez"),
            ("k3", "Santiago Andrade", "1712345678", PersonType.Natural, "Quito", "Cumbayá, Urb. Jardines del Este", "0998 765 432", "sandrade@gmail.com", null),
        ]);

        var requirements = AddRequirements(company,
        [
            (DeliveryRequirement.RepairCompletedKey, "Reparación completada", "Trabajo registrado."),
            ("temperature-test", "Prueba de temperatura registrada", "Delta T mínimo 10 °C."),
            ("customer-consent", "Conformidad del cliente", "Firma del responsable del sitio."),
        ]);

        AddOrder(company, requirements, 210, customers["k1"], "Aire acondicionado", "LG", "S18ET", "LG18-11002", "Control remoto",
            "Unidad exterior con óxido", "No enfría habitación 304", "27/11/2026 10:00", "Esteban Guamán", "Esteban Guamán",
            ServiceOrderStatus.Repairing, "Fuga en válvula de servicio.", "Soldadura y recarga de R410A.", 120m,
            ["27/11/2026 11:00", "27/11/2026 15:00", "28/11/2026 09:00"], [], [], [(products["R410A-11"], 1)], []);

        SeedClimatecStock(company, products);
        SeedPurchasing(company, products, customers.Values);
        SeedSales(company, products, customers.Values);
        SeedVisits(company, customers.Values);
        SeedCalendar(company, customers.Values, [uio, cue]);
        SeedTeams(company, [uio, cue], [.. _db.Memberships.Local.Where(m => m.CompanyId == company.Id)]);

        AddTool(company, "CL-01", "Bomba de vacío Value 6 CFM", "Refrigeración", ToolStatus.Assigned, "Cuenca", "Esteban Guamán", "05/11/2026",
            null, ["05/11/2026 · Asignada a Esteban Guamán"]);

        await _db.SaveChangesAsync(ct);
        return company;
    }

    // ---------------------------------------------------------------- Otras empresas de la plataforma

    private async Task<Company> SimpleCompanyAsync(string name, string legalName, string slug, string owner, string email, string country,
        string created, CompanyStatus status, InvitationStatus invitation, CancellationToken ct, string? invitationSent = null)
    {
        var company = NewCompany(name, legalName, slug, owner, email, country, created, status);
        var branch = AddBranch(company, "Matriz", "matriz", null);
        AddLocation(company, branch, "Bodega principal", "bodega", LocationType.Warehouse);
        AddRequirements(company,
        [
            (DeliveryRequirement.RepairCompletedKey, "Reparación completada", "El técnico registró el trabajo realizado."),
            ("customer-consent", "Conformidad del cliente", "Nombre y cédula de quien retira."),
        ]);
        if (status != CompanyStatus.Pending) await AddMemberAsync(company, email, owner, CompanyRole.CompanyOwner, [branch.Id], true);
        OwnerInvitation(company, email, owner, invitationSent ?? created + " 10:00", invitation);
        if (status == CompanyStatus.Suspended) company.Suspend("Falta de pago de 2 meses");
        await _db.SaveChangesAsync(ct);
        return company;
    }

    // ---------------------------------------------------------------- Ayudantes

    private Company NewCompany(string name, string legal, string slug, string owner, string email, string country, string created,
        CompanyStatus status)
    {
        var company = Company.Create(name, legal, slug, owner, email, country, InventoryMode.OwnLocations).Value;
        company.SetTechnicalPreferences(company.ReadTechnicalPreferences() with
        {
            FieldVisitChecklists = Nexo.Application.Visits.FieldVisits.InitialChecks()
        });
        var since = At(created + " 09:00");
        company.MarkCreated(since, null);
        var day = DateOnly.FromDateTime(since.ToOffset(TimeSpan.FromHours(-5)).DateTime);
        company.AssignPlan(_db.Plans.Single(p => p.Key == PlanKeys.Professional), Subscription.Paid(day, "Datos de ejemplo", since));
        if (status != CompanyStatus.Pending) company.Activate(day);
        _db.Companies.Add(company);
        return company;
    }

    private Branch AddBranch(Company company, string name, string code, string? city)
    {
        var branch = Branch.Create(name, code, city);
        branch.AssignCompany(company.Id);
        _db.Branches.Add(branch);
        return branch;
    }

    private void AddLocation(Company company, Branch branch, string name, string code, LocationType type)
    {
        var location = Location.Create(branch.Id, name, code, type);
        location.Update(branch.Id, name, type, branch.Address ?? branch.City, null, true, null, null, null, null);
        location.AssignCompany(company.Id);
        _db.Locations.Add(location);
        _locations[code] = location;
    }

    private async Task<AppUser> UserAsync(string email, string fullName, bool platformAdmin = false)
    {
        if (_users.TryGetValue(email, out var existing)) return existing;
        var user = AppUser.Create(email, fullName, DemoAccountsCreatedAt);
        user.IsPlatformAdmin = platformAdmin;
        var result = await userManager.CreateAsync(user, options.Value.Password);
        if (!result.Succeeded)
            throw new InvalidOperationException("No se pudo crear el usuario de ejemplo: " +
                                                string.Join(" ", result.Errors.Select(e => e.Description)));
        _users[email] = user;
        return user;
    }

    private AppUser Named(string fullName) => _users.Values.First(u => u.FullName == fullName);

    private async Task AddMemberAsync(Company company, string email, string name, CompanyRole role, IEnumerable<Guid> branches, bool active)
    {
        var user = await UserAsync(email, name);
        var membership = CompanyMembership.Create(company.Id, user.Id, role, branches, RoleLabel(role));
        if (!active) membership.Deactivate();
        _db.Memberships.Add(membership);
        user.LastCompanyId ??= company.Id;
    }

    private static string RoleLabel(CompanyRole role) => Application.Identity.RoleNames.Spanish(role);

    private void OwnerInvitation(Company company, string email, string name, string sent, InvitationStatus status) =>
        AddInvitation(company, InvitationKind.Owner, email, name, CompanyRole.CompanyOwner, [], sent, status);

    private void MemberInvitation(Company company, string email, string name, CompanyRole role, Guid[] branches, string sent,
        InvitationStatus status) => AddInvitation(company, InvitationKind.Member, email, name, role, branches, sent, status);

    private void AddInvitation(Company company, InvitationKind kind, string email, string name, CompanyRole role, Guid[] branches,
        string sent, InvitationStatus status)
    {
        var sentAt = At(sent);
        // El token de ejemplo no se entrega a nadie: solo se guarda un hash aleatorio.
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var invitation = Invitation.Create(company.Id, kind, email, name, role, branches, hash, sentAt, null);
        switch (status)
        {
            case InvitationStatus.Accepted:
                invitation.Accept(_users.TryGetValue(email, out var u) ? u.Id : Guid.Empty, sentAt.AddDays(1));
                break;
            case InvitationStatus.Expired:
                invitation.ExpireIfDue(sentAt + Invitation.DefaultLifetime);
                break;
            case InvitationStatus.Revoked:
                invitation.Revoke(sentAt.AddDays(2));
                break;
        }
        _db.Invitations.Add(invitation);
    }

    private Dictionary<string, Guid> AddProducts(Company company,
        (string Code, string Name, string Category, string Supplier, decimal Cost, decimal Cash, decimal? Card, bool Serial, int Min)[] items)
    {
        var map = new Dictionary<string, Guid>();
        foreach (var p in items)
        {
            var product = Product.Create(p.Code, p.Name, p.Category, p.Supplier, p.Cost, p.Cash, p.Card, p.Serial, p.Min);
            product.AssignCompany(company.Id);
            product.MarkCreated(company.CreatedAt.AddDays(2), null);
            _db.Products.Add(product);
            map[p.Code] = product.Id;
        }
        return map;
    }

    private Dictionary<string, Customer> AddCustomers(Company company,
        (string Key, string Name, string IdNumber, PersonType Type, string City, string Address, string Phone, string Email, string? Contact)[] items)
    {
        var map = new Dictionary<string, Customer>();
        foreach (var c in items)
        {
            var customer = Customer.Create(c.Name, c.IdNumber, c.Type, c.City, c.Address, c.Phone, c.Email, c.Contact);
            customer.AssignCompany(company.Id);
            _db.Customers.Add(customer);
            map[c.Key] = customer;
        }
        SeedCustomerData(company, map.Values);
        return map;
    }

    private List<DeliveryRequirement> AddRequirements(Company company, (string Key, string Title, string Description)[] items)
    {
        var list = items.Select((r, i) => DeliveryRequirement.Create(r.Key, r.Title, r.Description, i + 1)).ToList();
        foreach (var requirement in list)
        {
            requirement.AssignCompany(company.Id);
            _db.DeliveryRequirements.Add(requirement);
        }
        return list;
    }

    /// <summary>Reproduce la historia de una orden del prototipo con las reglas reales del dominio.</summary>
    private void AddOrder(Company company, List<DeliveryRequirement> requirements, int number, Customer customer, string type, string brand,
        string model, string serial, string accessories, string condition, string issue, string receivedAt, string receivedBy,
        string technician, ServiceOrderStatus target, string diagnosis, string work, decimal cost, string[] transitions,
        (string At, string By, string Text)[] notes, string[] files, (Guid Product, int Qty)[] parts, string[] checks)
    {
        var tech = Named(technician);
        var received = At(receivedAt);
        var order = ServiceOrder.Receive(company.Id, number, customer.Id, null, type, brand, model, serial, accessories, condition, issue,
            Named(receivedBy).Id, tech.Id, received);
        order.UpdateWork(diagnosis, work, cost);
        foreach (var (file, i) in files.Select((f, i) => (f, i))) order.AddAttachment(file, null, Named(receivedBy).Id, received.AddMinutes(i));
        foreach (var (product, qty) in parts) order.AddPart(product, qty, tech.Id, received.AddHours(4));

        var at = received;
        var step = 0;
        while (order.Status != target && order.NextStatus is { } next)
        {
            at = step < transitions.Length ? At(transitions[step]) : at.AddHours(1);
            Ensure(order.Advance(next, tech.Id, at));
            step++;
        }
        foreach (var (noteAt, by, text) in notes) Ensure(order.AddNote(text, Named(by).Id, At(noteAt)));
        foreach (var key in checks) Ensure(order.SetCheck(key, true, tech.Id, at));

        if (target == ServiceOrderStatus.Delivered)
        {
            var deliveredAt = step < transitions.Length ? At(transitions[step]) : at.AddHours(2);
            Ensure(order.Deliver(requirements, [.. requirements.Select(r => r.Key)], "Lcda. Martha Cedeño", "0912345678",
                DeliveryPayment.PaidAtCashier, null, Named("Carla Mendoza").Id, deliveredAt));
        }
        order.MarkCreated(received, Named(receivedBy).Id);
        _db.ServiceOrders.Add(order);
    }

    private void AddTool(Company company, string code, string name, string type, ToolStatus status, string location, string? responsible,
        string? from, string? due, string[] history)
    {
        var tool = Tool.Create(company.Id, code, name, type, status, location, responsible is null ? null : Named(responsible).Id,
            from is null ? null : Day(from), due is null ? null : Day(due));
        foreach (var entry in history)
        {
            var parts = entry.Split(" · ", 2);
            tool.AddHistory(Day(parts[0]), parts[1]);
        }
        _db.Tools.Add(tool);
    }

    private void PlatformAudit(string at, AppUser who, AuditCategory category, Company company, string description) =>
        _db.AuditLogs.Add(AuditLog.Create(AuditScope.Platform, category, company.Id, At(at), who.Id, who.FullName, "seed", description,
            "Company", company.Id.ToString()));

    private static void Ensure(Result result)
    {
        if (result.IsFailure) throw new InvalidOperationException($"Datos de ejemplo inválidos: {result.Error!.Message}");
    }

    /// <summary>Fecha y hora local de Ecuador (dd/MM/yyyy HH:mm) convertida a UTC.</summary>
    private static DateTimeOffset At(string value) =>
        new DateTimeOffset(DateTime.ParseExact(value, "dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), Ecuador).ToUniversalTime();

    private static DateOnly Day(string value) => DateOnly.ParseExact(value, "dd/MM/yyyy", CultureInfo.InvariantCulture);

    [LoggerMessage(Level = LogLevel.Information, Message = "Datos de ejemplo cargados: {Users} usuarios.")]
    private partial void LogSeeded(int users);
}
