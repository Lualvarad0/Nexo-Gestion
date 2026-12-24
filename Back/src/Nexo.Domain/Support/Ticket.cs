using Nexo.Domain.Common;

namespace Nexo.Domain.Support;

public enum TipoTicket { Error, Sugerencia, Consulta }
public enum PrioridadTicket { Baja, Media, Alta }
public enum EstadoTicket { Abierto, EnRevision, EsperandoRespuesta, Resuelto, Cerrado }
public enum TipoEventoTicket { EstadoCambiado, PrioridadCambiada, Asignado }

public sealed class Ticket : Entity, ITenantEntity
{
    private Ticket() { }

    public long Numero { get; private set; }
    public Guid CompanyId { get; private set; }
    public Guid UsuarioId { get; private set; }
    public TipoTicket Tipo { get; private set; }
    public string Modulo { get; private set; } = "";
    public PrioridadTicket Prioridad { get; private set; }
    public EstadoTicket Estado { get; private set; }
    public string Asunto { get; private set; } = "";
    public Guid? AsignadoAId { get; private set; }
    public string? DatosTecnicos { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset ActualizadoEn { get; private set; }
    public DateTimeOffset? PrimeraRespuestaEn { get; private set; }
    public DateTimeOffset? ResueltoEn { get; private set; }
    public DateTimeOffset? CerradoEn { get; private set; }
    public int? Calificacion { get; private set; }
    public string? ComentarioCalificacion { get; private set; }
    public DateTimeOffset UltimoUsuarioEn { get; private set; }
    public DateTimeOffset? UltimoSoporteEn { get; private set; }
    public DateTimeOffset? UsuarioLeidoEn { get; private set; }
    public DateTimeOffset? SoporteLeidoEn { get; private set; }
    public Guid Revision { get; private set; } = Guid.NewGuid();

    public static string Formatear(long numero) => $"TK-{numero:D4}";

    public static Ticket Crear(Guid empresa, Guid usuario, TipoTicket tipo, string modulo, PrioridadTicket prioridad,
        string asunto, string? datos, DateTimeOffset ahora) => new()
    {
        CompanyId = empresa, UsuarioId = usuario, Tipo = tipo, Modulo = modulo, Prioridad = prioridad,
        Asunto = asunto, DatosTecnicos = datos, CreadoEn = ahora, ActualizadoEn = ahora, UltimoUsuarioEn = ahora,
    };

    public void Mensaje(bool soporte, bool interno, DateTimeOffset ahora)
    {
        if (!interno)
        {
            ActualizadoEn = ahora;
            if (soporte)
            {
                PrimeraRespuestaEn ??= ahora;
                UltimoSoporteEn = ahora;
            }
            else
            {
                UltimoUsuarioEn = ahora;
                UsuarioLeidoEn = ahora;
            }
        }
        Revision = Guid.NewGuid();
    }

    public bool PuedeCambiarA(EstadoTicket estado) => estado == Estado || (Estado, estado) switch
    {
        (EstadoTicket.Abierto, EstadoTicket.EnRevision or EstadoTicket.EsperandoRespuesta or EstadoTicket.Resuelto) => true,
        (EstadoTicket.EnRevision or EstadoTicket.EsperandoRespuesta, EstadoTicket.Abierto) => true,
        (EstadoTicket.Resuelto, EstadoTicket.Abierto or EstadoTicket.EsperandoRespuesta or EstadoTicket.EnRevision) => true,
        (EstadoTicket.EnRevision, EstadoTicket.EsperandoRespuesta or EstadoTicket.Resuelto) => true,
        (EstadoTicket.EsperandoRespuesta, EstadoTicket.EnRevision or EstadoTicket.Resuelto) => true,
        (EstadoTicket.Resuelto, EstadoTicket.Cerrado) => true,
        _ => false,
    };

    public bool PuedeReabrir(DateTimeOffset ahora) =>
        Estado is EstadoTicket.Resuelto or EstadoTicket.Cerrado && ResueltoEn is { } fecha && ahora <= fecha.AddDays(7);

    public void CambiarEstado(EstadoTicket estado, bool soporte, DateTimeOffset ahora)
    {
        Estado = estado;
        if (estado == EstadoTicket.Resuelto) ResueltoEn = ahora;
        if (estado == EstadoTicket.Cerrado) CerradoEn = ahora;
        if (estado is EstadoTicket.EnRevision or EstadoTicket.Abierto or EstadoTicket.EsperandoRespuesta)
        {
            ResueltoEn = null;
            CerradoEn = null;
            Calificacion = null;
            ComentarioCalificacion = null;
        }
        if (soporte) UltimoSoporteEn = ahora;
        ActualizadoEn = ahora;
        Revision = Guid.NewGuid();
    }

    public void CambiarPrioridad(PrioridadTicket prioridad, DateTimeOffset ahora)
    {
        Prioridad = prioridad;
        ActualizadoEn = ahora;
        Revision = Guid.NewGuid();
    }

    public void Asignar(Guid? usuarioId, DateTimeOffset ahora)
    {
        AsignadoAId = usuarioId;
        ActualizadoEn = ahora;
        Revision = Guid.NewGuid();
    }

    public void Leer(bool soporte, DateTimeOffset ahora)
    {
        if (soporte) SoporteLeidoEn = ahora;
        else UsuarioLeidoEn = ahora;
        Revision = Guid.NewGuid();
    }

    public void Calificar(int valor, string? comentario)
    {
        Calificacion = valor;
        ComentarioCalificacion = comentario;
        Revision = Guid.NewGuid();
    }
}

public sealed class TicketMensaje : Entity, ITenantEntity
{
    private TicketMensaje() { }
    public Guid CompanyId { get; private set; }
    public Guid TicketId { get; private set; }
    public Guid? AutorId { get; private set; }
    public bool EsSoporte { get; private set; }
    public bool EsNotaInterna { get; private set; }
    public string Contenido { get; private set; } = "";
    public DateTimeOffset CreadoEn { get; private set; }
    public DateTimeOffset? LeidoEn { get; private set; }

    public static TicketMensaje Crear(Ticket ticket, Guid? autor, bool soporte, bool interno, string contenido, DateTimeOffset ahora) =>
        new() { CompanyId = ticket.CompanyId, TicketId = ticket.Id, AutorId = autor, EsSoporte = soporte,
            EsNotaInterna = interno, Contenido = contenido, CreadoEn = ahora };
}

public sealed class TicketAdjunto : Entity, ITenantEntity
{
    private TicketAdjunto() { }
    public Guid CompanyId { get; private set; }
    public Guid MensajeId { get; private set; }
    public string NombreArchivo { get; private set; } = "";
    public string TipoMime { get; private set; } = "";
    public int TamanoBytes { get; private set; }
    /// <summary>Nulo cuando el archivo ya está en S3, en <see cref="StorageKey"/>.</summary>
    public byte[]? Contenido { get; private set; }
    public string? StorageKey { get; private set; }

    public static TicketAdjunto Crear(TicketMensaje mensaje, string nombre, string tipo, byte[] contenido) =>
        new() { CompanyId = mensaje.CompanyId, MensajeId = mensaje.Id, NombreArchivo = nombre, TipoMime = tipo,
            TamanoBytes = contenido.Length, Contenido = contenido };
}

public sealed class TicketEvento : Entity, ITenantEntity
{
    private TicketEvento() { }
    public Guid CompanyId { get; private set; }
    public Guid TicketId { get; private set; }
    public TipoEventoTicket Tipo { get; private set; }
    public string? ValorAnterior { get; private set; }
    public string? ValorNuevo { get; private set; }
    public Guid? AutorId { get; private set; }
    public DateTimeOffset CreadoEn { get; private set; }

    public static TicketEvento Crear(Ticket ticket, TipoEventoTicket tipo, string? anterior, string? nuevo, Guid? autor,
        DateTimeOffset ahora) => new()
    {
        CompanyId = ticket.CompanyId, TicketId = ticket.Id, Tipo = tipo,
        ValorAnterior = anterior, ValorNuevo = nuevo, AutorId = autor, CreadoEn = ahora,
    };
}

