namespace Nexo.Application.Common;

/// <summary>Tokens opacos de un solo uso (invitaciones, refresh tokens). Solo se guarda su hash.</summary>
public interface ISecureTokens
{
    (string Token, string Hash) Generate();
    string Hash(string token);
}

/// <summary>Enlaces públicos de la aplicación web (para correos).</summary>
public interface IAppLinks
{
    string Invitation(string token);
    string Page(string path);

    /// <summary>Dirección que atiende las dudas de los clientes; también recibe las respuestas a los correos.</summary>
    string SupportEmail { get; }
}

/// <summary>Olvida la caché de módulos de una empresa para que un cambio en Configuración se aplique de inmediato.</summary>
public interface ICompanyModuleCache
{
    void Forget(Guid companyId);
}
