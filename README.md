# DNS Manager 2.2.1

DNS Manager es una aplicacion educativa para que estudiantes de la Universidad ORT Uruguay practiquen la publicacion y administracion de DNS sin tener que comprar un dominio. Cada usuario autenticado puede buscar y registrar un subdominio dentro de una de las zonas habilitadas por la institucion.

Produccion: `https://dnsmanager.federicod.com`

## Para usarlo en clase

- La [guía DNS](https://dnsmanager.federicod.com/#guia) permite comparar A, CNAME, TXT, MX y NS. Para cada registro, el carrusel muestra una consulta en Windows CMD, PowerShell y Mac/Linux. Las respuestas son simuladas y se pueden leer sin cuenta ni acceso a Cloudflare.
- [Autoevaluación](https://dnsmanager.federicod.com/#ejercicios) plantea cinco situaciones con devolución inmediata. No registra calificaciones.
- [Buscar subdominio](https://dnsmanager.federicod.com/Search) requiere la cuenta institucional. Los cambios que se confirmen se publican en DNS real.
- En [Mis subdominios](https://dnsmanager.federicod.com/Domain/My) podés copiar la consulta del registro base. Entrá en **Administrar** para consultar cada registro alojado o los NS de una delegación. En cada fila elegí Windows CMD, PowerShell, Mac o Linux y pulsá **Copiar**.

La [guía para docentes](docs/practica-dns.md) propone una práctica sin compras, con verificación y limpieza. El servicio es una iniciativa de docentes de la Facultad de Ingeniería y el soporte corresponde al curso.

## Que permite hacer

- Autenticarse con el tenant Entra ID `fi365.ort.edu.uy`.
- Buscar un subdominio disponible en `tda.lat`, `marketplace.uy` o `therealcake.com`.
- Registrar un subdominio en modo `Hosted`, eligiendo un registro base A o CNAME administrado desde la aplicacion.
- Registrar un subdominio en modo `Delegated`, publicando registros NS hacia nameservers externos.
- Administrar registros A, CNAME, TXT y MX dentro de un subdominio alojado.
- Agregar o quitar nameservers en una delegacion.
- Eliminar el subdominio y sus registros asociados de Cloudflare y MariaDB.

La aplicacion no registra dominios ante un registrar. Entrega subdominios dentro de zonas compartidas que ya son administradas por Cloudflare.

## Arquitectura

| Componente | Implementacion |
| --- | --- |
| Interfaz | ASP.NET Core MVC sobre .NET 8, con vistas Razor |
| Identidad | Microsoft Entra ID mediante OpenID Connect y `Microsoft.Identity.Web` |
| Logica DNS | Proyecto `uy.federicod.dnsmanager.logic`, usando `CloudFlare.Client` y llamadas REST puntuales |
| DNS autoritativo | Cloudflare para las tres zonas habilitadas |
| Persistencia | MySQL/MariaDB mediante `MySqlConnector` y SQL parametrizado |
| Produccion | Kestrel en `127.0.0.1:5088`, administrado por `systemd` y publicado por Apache/cPanel |
| TLS | Let's Encrypt mediante AutoSSL, con redireccion publica permanente a HTTPS |

Cloudflare conserva el estado DNS efectivo. MySQL/MariaDB registra usuarios, zonas habilitadas, propiedad logica de los subdominios, el tipo de registro base Hosted y metadatos auxiliares. La lista de zonas ofrecidas por la interfaz sale de la tabla `Zones`, lo que evita exponer automaticamente cualquier otra zona visible para el token.

Al agregar registros dentro de un dominio Hosted, el campo `Name` acepta una etiqueta corta, un nombre relativo terminado en el dominio reservado o el FQDN completo. Los nombres DNS y targets CNAME pueden incluir el punto final opcional y etiquetas de validacion con `_`, como las entregadas por AWS ACM.

Las decisiones de arquitectura y sus motivos estan detalladas en [docs/architecture.md](docs/architecture.md).

## Estructura del repositorio

- `uy.federicod.dnsmanager/`: aplicacion MVC, autenticacion, controladores y vistas.
- `uy.federicod.dnsmanager.logic/`: reglas de dominios, acceso a Cloudflare y persistencia MariaDB.
- `schema/mysql/`: esquema, seed y migraciones reproducibles de la base productiva.
- `deploy/almalinux/`: unidad `systemd` e include de Apache usados como referencia.
- `docs/deployment-almalinux-cpanel.md`: despliegue y operacion de produccion.
- `docs/cloudflare-account-token.md`: permisos, validacion y rotacion del token de Cloudflare.
- `AGENTS.md`: contrato operativo para agentes que modifiquen o desplieguen el proyecto.

## Desarrollo

Requisitos:

- .NET SDK 8.
- MySQL/MariaDB con el esquema de `schema/mysql/001_create_dnsmanager.sql`.
- Configuracion local fuera del control de versiones, preferentemente mediante Secret Manager o `appsettings.Development.json` ignorado.

Compilar la aplicacion web:

```powershell
dotnet build uy.federicod.dnsmanager/uy.federicod.dnsmanager.UI.csproj
```

Validar la interfaz y generar una entrega reproducible desde la raíz del repositorio con el SDK y el runtime .NET 8 instalados. Si usás un SDK más reciente, también necesitás el runtime 8 para ejecutar las pruebas.

```powershell
dotnet restore uy.federicod.dnsmanager.tests -p:NuGetAuditMode=all
dotnet test uy.federicod.dnsmanager.tests -c Release --no-restore
dotnet publish uy.federicod.dnsmanager/uy.federicod.dnsmanager.UI.csproj -c Release -r linux-x64 --self-contained false -o artifacts/release-2.2.1
```

Para revisar el conector de MySQL, ejecutá `dotnet list uy.federicod.dnsmanager.logic package` y `dotnet list uy.federicod.dnsmanager package --vulnerable --include-transitive`. Contrastá la versión resuelta con los [avisos del mantenedor](https://github.com/mysql-net/MySqlConnector/security/advisories). La entrega 2.2.1 usa `MySqlConnector 3.1.0`.

Para comprobar los comandos, las vistas de gestión y los ejemplos de la guía, ejecutá `dotnet test uy.federicod.dnsmanager.tests -c Release --filter "FullyQualifiedName~Lookup|FullyQualifiedName~QueryExamples"`. Las pruebas de gestión usan datos ficticios en memoria. En el navegador, abrí `/#guia`, seleccioná PowerShell y cambiá de A a MX. Comprobá que se mantenga PowerShell, aparezca la prioridad y puedas avanzar a Mac/Linux y volver a CMD.

Para desarrollo local, usá `dotnet run --project uy.federicod.dnsmanager/uy.federicod.dnsmanager.UI.csproj` y abrí la dirección HTTPS que anuncia Kestrel. La portada y los ejercicios no necesitan base ni token. La gestión requiere configuración externa y acceso a los servicios. Las pruebas web usan un servidor en memoria y metadatos OIDC simulados. No escriben registros DNS.

No se requiere Node para compilar. CSS, JavaScript, imagen, íconos y fuente local se incluyen en la publicación. Usá un directorio nuevo para cada entrega y verificá que no contenga configuración de desarrollo.

La solucion tambien conserva el proyecto historico de SQL Server. Para validar el runtime actual se debe compilar el `.csproj` web, ya que el `.sqlproj` puede requerir herramientas SSDT que no forman parte del entorno .NET normal.

## Seguridad y configuracion

- La autenticacion productiva siempre debe quedar en `Authentication__Provider=Entra`.
- `Authentication__Provider=Test` existe exclusivamente para pruebas controladas y debe deshabilitarse antes de terminar cualquier intervencion.
- Ningun token, password o client secret debe guardarse en el repositorio ni aparecer en logs o salidas de comandos.
- Produccion utiliza un **Account Owned API Token** de Cloudflare. No es un token de usuario; su procedimiento correcto esta en [docs/cloudflare-account-token.md](docs/cloudflare-account-token.md).
- El callback registrado en Entra ID debe ser `https://dnsmanager.federicod.com/signin-oidc`.

El endpoint anonimo `/healthz` sirve como liveness basico. Las rutas funcionales requieren autenticacion.
