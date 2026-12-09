/** Contratos de /api/inventario (inventario de taller: repuestos, insumos y herramientas). */

export type ItemKind = 'SaleProduct' | 'SparePart' | 'Supply' | 'Tool';
export type UnitOfMeasure = 'Unit' | 'Meter' | 'Liter' | 'Milliliter' | 'Gram' | 'Syringe' | 'Can' | 'Roll' | 'Box';
export type LocationType = 'Warehouse' | 'Store' | 'Premises' | 'Other' | 'TechnicianKit' | 'Vehicle' | 'Workshop';
export type MovementType =
  | 'Entry' | 'Exit' | 'Transfer' | 'Sale' | 'Adjustment' | 'ServiceUse' | 'SupplyUse' | 'Reserve' | 'ReleaseReservation' | 'Return';
export type WorkshopToolStatus = 'Available' | 'Assigned' | 'InField' | 'Maintenance' | 'Overdue' | 'Retired';
export type LoanDestination = 'Store' | 'Visit' | 'Vehicle';

export interface InventoryPermissions { gestionar: boolean; verCostos: boolean; gestionarHerramientas: boolean; miKitId: string | null }

export interface InventorySummary {
  articulos: number;
  bajoMinimo: number;
  conReservas: number;
  valorStock: number | null;
  ordenesEsperandoRepuesto: { ordenId: string; codigo: string; nota: string | null }[];
  herramientasVencidas: number;
  kitReponer: number;
  permisos: InventoryPermissions;
}

export interface StockAtLocation { ubicacionId: string; nombre: string; tipo: LocationType; cantidad: number; reservado: number }

export interface ArticleRow {
  id: string;
  codigo: string;
  nombre: string;
  categoria: string;
  tipo: ItemKind;
  unidad: UnitOfMeasure;
  permiteDecimales: boolean;
  seCobraPorUnidad: boolean;
  icono: string | null;
  activo: boolean;
  controlaSerie: boolean;
  stockMinimo: number;
  stock: number;
  reservado: number;
  disponible: number;
  costo: number | null;
  precio: number | null;
  seCobra: boolean;
  estado: 'Agotado' | 'Bajo' | 'Ok';
  ubicaciones: StockAtLocation[];
  ordenesEsperando: string[];
  proveedor: string | null;
}

export interface ArticlePage { items: ArticleRow[]; total: number; pagina: number; tamano: number; categorias: string[] }

export interface ArticleQuery { q: string; tipo: string; categoria: string; filtro: string; pagina: number }

export interface SaveArticle {
  codigo: string;
  nombre: string;
  categoria: string;
  tipo: ItemKind;
  unidad: UnitOfMeasure;
  permiteDecimales: boolean;
  seCobraPorUnidad: boolean;
  stockMinimo: number;
  costoInicial: number | null;
  precioVenta: number | null;
  controlaSerie: boolean;
  icono: string | null;
  proveedor: string | null;
  activo: boolean;
}

export interface EntryLine { articuloId: string; cantidad: number; costoUnitario: number; series: string[] | null }
export interface RegisterEntry { proveedor: string | null; numeroFactura: string | null; fecha: string | null; ubicacionId: string | null; lineas: EntryLine[] }
export interface RegisterTransfer { origenId: string; destinoId: string; lineas: { articuloId: string; cantidad: number; series: string[] | null }[]; solicitudId: string | null; nota: string | null }
export interface RegisterAdjustment { ubicacionId: string; lineas: { articuloId: string; cantidadContada: number }[]; motivo: string }

export interface MovementRow {
  id: string;
  fecha: string;
  tipo: MovementType;
  articuloId: string;
  articulo: string;
  codigo: string;
  unidad: UnitOfMeasure;
  cantidad: number;
  origen: string | null;
  destino: string | null;
  motivo: string;
  referencia: string | null;
  usuario: string;
  ordenId: string | null;
  ordenCodigo: string | null;
  visitaId: string | null;
}

export interface MovementQuery { desde: string; hasta: string; tipo: string; articuloId: string; ordenId: string }

export interface LocationOption { id: string; nombre: string; tipo: LocationType; responsableId: string | null; responsable: string | null }

export interface KitLine {
  articuloId: string; codigo: string; nombre: string; unidad: UnitOfMeasure; icono: string | null; permiteDecimales: boolean;
  actual: number; ideal: number; faltante: number;
}
export interface KitTool { id: string; codigo: string; nombre: string; estado: WorkshopToolStatus; vencida: boolean; devolverEl: string | null }
export interface Kit {
  ubicacionId: string; nombre: string; responsableId: string | null; responsable: string | null; vehiculo: string | null;
  lineas: KitLine[]; herramientas: KitTool[]; solicitudPendiente: boolean; porReponer: number;
}
export interface ReplenishmentRequest {
  id: string; ubicacionId: string; kit: string; solicitante: string; fecha: string; lineas: { articuloId: string; ideal: number }[]; nota: string | null;
}

export interface ToolRow {
  id: string; codigo: string; nombre: string; categoria: string; estado: WorkshopToolStatus; vencida: boolean;
  responsableId: string | null; responsable: string | null; ubicacion: string; desde: string | null; devolverEl: string | null;
  proximoMantenimiento: string | null; motivoBaja: string | null; destino: LoanDestination | null;
}
export interface ToolCounts { todas: number; disponibles: number; prestadas: number; enMantenimiento: number; vencidas: number; dadasDeBaja: number }
export interface ToolsView { items: ToolRow[]; conteo: ToolCounts; personas: { id: string; nombre: string }[]; gestionar: boolean; yo: string | null }
export interface SaveWorkshopTool { codigo: string; nombre: string; categoria: string; ubicacion: string | null; proximoMantenimiento: string | null }
export interface ToolHistory {
  herramienta: ToolRow;
  eventos: { fecha: string; descripcion: string }[];
  prestamos: { id: string; usuario: string; destino: LoanDestination; desde: string; devolverEl: string | null; devueltaEl: string | null; estadoAlDevolver: string | null; observaciones: string | null }[];
}

export interface Recipe { id: string; tipoServicio: string; lineas: { articuloId: string; nombre: string; unidad: UnitOfMeasure; cantidad: number }[] }
export interface SaveRecipe { tipoServicio: string; lineas: { articuloId: string; cantidad: number }[] }
export interface InventorySettings { permitirStockNegativo: boolean }

export interface MaterialLine {
  id: string | null; articuloId: string; codigo: string; nombre: string; tipo: ItemKind; unidad: UnitOfMeasure; permiteDecimales: boolean;
  icono: string | null; ubicacionId: string; ubicacion: string; cantidad: number; disponible: number; costoUnitario: number | null;
  precioUnitario: number; seCobra: boolean; sugerido: boolean; confirmado: boolean;
}
export interface MaterialsSummary { materialesCobrados: number; manoDeObra: number; totalCliente: number; costoMateriales: number | null; margen: number | null }
export interface Materials {
  ordenId: string | null; visitaId: string | null; codigo: string; equipo: string; cliente: string; tipoServicio: string | null; receta: string | null;
  ubicacionPorDefecto: LocationOption; ubicaciones: LocationOption[]; confirmado: boolean; puedeEditar: boolean; verCostos: boolean;
  esperandoRepuesto: boolean; lineas: MaterialLine[]; resumen: MaterialsSummary; tiposServicio: string[];
}
export interface SaveMaterials { tipoServicio: string | null; lineas: { articuloId: string; cantidad: number; ubicacionId: string | null; sugerido: boolean }[] }
export interface ArticleSearchResult {
  id: string; codigo: string; nombre: string; tipo: ItemKind; unidad: UnitOfMeasure; permiteDecimales: boolean; icono: string | null;
  precio: number | null; seCobra: boolean; disponible: number; disponibleTotal: number;
}
