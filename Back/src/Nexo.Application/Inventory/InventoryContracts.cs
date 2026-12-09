using Nexo.Domain.Catalog;
using Nexo.Domain.Inventory;
using Nexo.Domain.Platform;
using Nexo.Domain.Tools;

namespace Nexo.Application.Inventory;

// Contratos de /api/inventario (rediseño de Inventario). Nombres en español, como el tablero y las visitas.

public sealed record OrdenEsperando(Guid OrdenId, string Codigo, string? Nota);

public sealed record InventarioResumen(int Articulos, int BajoMinimo, int ConReservas, decimal? ValorStock,
    IReadOnlyList<OrdenEsperando> OrdenesEsperandoRepuesto, int HerramientasVencidas, int KitReponer, InventarioPermisos Permisos);

public sealed record InventarioPermisos(bool Gestionar, bool VerCostos, bool GestionarHerramientas, Guid? MiKitId);

public sealed record ExistenciaUbicacion(Guid UbicacionId, string Nombre, LocationType Tipo, decimal Cantidad, decimal Reservado);

public sealed record ArticuloFila(
    Guid Id, string Codigo, string Nombre, string Categoria, ItemKind Tipo, UnitOfMeasure Unidad, bool PermiteDecimales,
    bool SeCobraPorUnidad, string? Icono, bool Activo, bool ControlaSerie, decimal StockMinimo, decimal Stock, decimal Reservado,
    decimal Disponible, decimal? Costo, decimal? Precio, bool SeCobra, string Estado, IReadOnlyList<ExistenciaUbicacion> Ubicaciones,
    IReadOnlyList<string> OrdenesEsperando, string? Proveedor);

public sealed record ArticulosPagina(IReadOnlyList<ArticuloFila> Items, int Total, int Pagina, int Tamano, IReadOnlyList<string> Categorias);

public sealed record GuardarArticulo(
    string Codigo, string Nombre, string Categoria, ItemKind Tipo, UnitOfMeasure Unidad, bool PermiteDecimales, bool SeCobraPorUnidad,
    decimal StockMinimo, decimal? CostoInicial, decimal? PrecioVenta, bool ControlaSerie, string? Icono, string? Proveedor, bool Activo = true);

public sealed record LineaEntrada(Guid ArticuloId, decimal Cantidad, decimal CostoUnitario, IReadOnlyList<string>? Series);
public sealed record RegistrarEntrada(string? Proveedor, string? NumeroFactura, DateOnly? Fecha, Guid? UbicacionId, IReadOnlyList<LineaEntrada> Lineas);

public sealed record LineaTraspaso(Guid ArticuloId, decimal Cantidad, IReadOnlyList<string>? Series);
public sealed record RegistrarTraspaso(Guid OrigenId, Guid DestinoId, IReadOnlyList<LineaTraspaso> Lineas, Guid? SolicitudId, string? Nota);

public sealed record LineaAjuste(Guid ArticuloId, decimal CantidadContada);
public sealed record RegistrarAjuste(Guid UbicacionId, IReadOnlyList<LineaAjuste> Lineas, string Motivo);

public sealed record MovimientoFila(
    Guid Id, DateTimeOffset Fecha, MovementType Tipo, Guid ArticuloId, string Articulo, string Codigo, UnitOfMeasure Unidad,
    decimal Cantidad, string? Origen, string? Destino, string Motivo, string? Referencia, string Usuario, Guid? OrdenId,
    string? OrdenCodigo, Guid? VisitaId);

public sealed record UbicacionOpcion(Guid Id, string Nombre, LocationType Tipo, Guid? ResponsableId, string? Responsable);

public sealed record KitLinea(Guid ArticuloId, string Codigo, string Nombre, UnitOfMeasure Unidad, string? Icono, bool PermiteDecimales,
    decimal Actual, decimal Ideal, decimal Faltante);

public sealed record KitHerramienta(Guid Id, string Codigo, string Nombre, ToolStatus Estado, bool Vencida, DateOnly? DevolverEl);

public sealed record KitDto(Guid UbicacionId, string Nombre, Guid? ResponsableId, string? Responsable, string? Vehiculo,
    IReadOnlyList<KitLinea> Lineas, IReadOnlyList<KitHerramienta> Herramientas, bool SolicitudPendiente, int PorReponer);

public sealed record IdealKit(Guid ArticuloId, decimal Ideal);
public sealed record GuardarIdealKit(IReadOnlyList<IdealKit> Lineas);
public sealed record SolicitarReposicion(string? Nota);

public sealed record SolicitudReposicionDto(Guid Id, Guid UbicacionId, string Kit, string Solicitante, DateTimeOffset Fecha,
    IReadOnlyList<IdealKit> Lineas, string? Nota);

public sealed record RecetaLinea(Guid ArticuloId, decimal Cantidad);
public sealed record RecetaDto(Guid Id, string TipoServicio, IReadOnlyList<RecetaLineaDto> Lineas);
public sealed record RecetaLineaDto(Guid ArticuloId, string Nombre, UnitOfMeasure Unidad, decimal Cantidad);
public sealed record GuardarReceta(string TipoServicio, IReadOnlyList<RecetaLinea> Lineas);

public sealed record InventarioConfiguracion(bool PermitirStockNegativo);
