# DNS Manager on AlmaLinux/cPanel

Production URL: `https://dnsmanager.federicod.com`

This document covers the production deployment. For product behavior and architecture, see [architecture.md](architecture.md). For Cloudflare credentials, permissions, validation, and rotation, see [cloudflare-account-token.md](cloudflare-account-token.md).

## Runtime

- Publish as framework-dependent `linux-x64` from `uy.federicod.dnsmanager/uy.federicod.dnsmanager.UI.csproj`; the server has ASP.NET Core Runtime 8 installed from AlmaLinux AppStream.
- Run under `systemd` as user `fdcom`. The original self-contained target is also valid, but production uses framework-dependent deployment to avoid large SCP transfers.
- Serve Kestrel on `127.0.0.1:5088` behind Apache reverse proxy.
- Redirect HTTP to HTTPS in the cPanel non-SSL vhost include, with an exception for `/.well-known/acme-challenge/` and `/.well-known/pki-validation/` so AutoSSL DCV can renew certificates.
- Set `Cache-Control: no-store` on the Apache include because cPanel nginx proxy caching can otherwise serve authenticated HTML after switching auth modes.
- Keep `dnsmanager.federicod.com` included in AutoSSL. If the certificate becomes self-signed, check `SSL get_autossl_excluded_domains` and remove `dnsmanager.federicod.com` from the excluded list before running `/usr/local/cpanel/bin/autossl_check --user fdcom`.
- Keep `Authentication__Provider=Entra` in production. Use `Test` only during controlled smoke tests.
- `appsettings.Development.json` is intentionally ignored by git and excluded from publish output; do not copy it to production.
- Use an Account Owned API Token for Cloudflare. Validate it with the account token endpoint and functional DNS operations; the user token verification endpoint is not valid for this credential type.

## Required Environment

Store production values in `/etc/dnsmanager/dnsmanager.env` with root-only permissions:

```ini
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=http://127.0.0.1:5088
Authentication__Provider=Entra
# AzureAd__ClientSecret=...
Cloudflare__ApiKey=...
Cloudflare__UserName=token
ConnectionStrings__default=Server=localhost;Database=fdcom_dnsmanager;User ID=fdcom_dnsmanager;Password=...;SslMode=Preferred;TreatTinyAsBoolean=true;
```

`AzureAd__ClientSecret` is only required if the app registration is changed to a confidential client/auth-code flow. The deployed configuration currently challenges Entra with `response_type=id_token` for tenant `fi365.ort.edu.uy`.

`Cloudflare__ApiKey` is the secret value of the Account Owned API Token. Keep the environment file at mode `600`, owned by `root:root`, and follow [cloudflare-account-token.md](cloudflare-account-token.md) for every rotation. Do not commit the token or use `/user/tokens/verify` to validate it.

For temporary test auth only:

```ini
Authentication__Provider=Test
Authentication__Test__UserName=codex-test@fi365.ort.edu.uy
Authentication__Test__DisplayName=Codex Test User
```

Return `Authentication__Provider` to `Entra` before handing the service back.

## Database

Create the MySQL/MariaDB database and least-privilege user, then run:

```bash
mysql fdcom_dnsmanager < schema/mysql/001_create_dnsmanager.sql
```

The seed zones are `tda.lat`, `marketplace.uy`, and `therealcake.com`.

The production server reported MySQL `8.0.46` on 2026-07-19. The schema remains compatible with MariaDB through `MySqlConnector`. For an existing installation, apply incremental migrations in order; Hosted A/CNAME support requires:

```bash
mysql fdcom_dnsmanager < schema/mysql/002_add_hosted_record_type.sql
```

The migration is idempotent, adds `Domains.HostedRecordType`, backfills existing Hosted registrations to `A`, and leaves Delegated registrations with a null subtype.

## Hosted A/CNAME smoke test

Do not expose `Authentication__Provider=Test` through the public virtual host. Start a temporary instance on a different loopback port with a root-only copy of the environment file, override only the authentication provider and URL, and reach it through an SSH tunnel. Use unique A and CNAME names, verify Cloudflare and public DNS, delete both registrations through the application, and confirm that no DNS or database rows remain.

The public service must remain on `Authentication__Provider=Entra`. Remove the temporary environment file and transient unit after the test.

For descendant CNAME validation, include at least one service-style record whose owner and target contain underscores and whose pasted values end in a dot. Confirm that the application removes the final dot for Cloudflare, accepts the same values without it, and displays validation errors after redirect instead of silently collapsing the form.

## Validation

```bash
systemctl status dnsmanager --no-pager
curl -i https://dnsmanager.federicod.com/healthz
curl -i http://dnsmanager.federicod.com/
curl -i https://dnsmanager.federicod.com/Domain/My
```

Protected routes must redirect to the Universidad ORT Entra tenant when `Authentication__Provider=Entra`.

## Mantenimiento de dependencias y permisos

En este host compartido, `/home/fdcom/apps/dnsmanager/releases` y los directorios de entrega deben permitir acceso únicamente a `fdcom` y root. Apache envía las peticiones por HTTP a Kestrel y no necesita recorrer las entregas. La configuración de la aplicación debe tener modo 0600. Mantener el fichero de entorno de systemd protegido como arriba.

Antes de reemplazar una entrega, cotejar el identificador del código servido y el manifiesto NuGet de la release. Si una entrega histórica contiene vistas compiladas que difieren del árbol Git limpio, un mantenimiento exclusivo de dependencias puede conservar el ejecutable, los ensamblados propios y los contenidos instalados e incorporar las dependencias y el manifiesto de la publicación compatible. Verificar los hashes de los archivos conservados, probar el directorio nuevo con Entra en loopback y conservar la entrega anterior como reversión. Validar el endpoint de salud y los desafíos de autenticación después de activar el enlace. Para auditar todas las dependencias se puede usar `dotnet restore -p:NuGetAuditMode=all`.

### Comprobación de MySqlConnector

Para la versión 2.2.1, comprobar que `uy.federicod.dnsmanager.UI.deps.json` identifica `MySqlConnector/3.1.0` y cotejar el SHA-256 de `MySqlConnector.dll` con la biblioteca `lib/net8.0` del paquete NuGet verificado. Publicar el directorio completo, incluidas las dependencias transitivas de registro, inyección de dependencias y diagnóstico.

Antes de activar la entrega, probar con una identidad sintética en una instancia privada según los pasos 3 y 4. Los GET de `/Search` y `/Domain/My` deben mostrar las zonas habilitadas y la lista de esa identidad, que puede estar vacía. Así se prueban lecturas asíncronas y parametrizadas sin modificar datos. El endpoint `/healthz` solo verifica que el proceso responde. Detener la instancia temporal, retirar el socket y verificar Entra antes de activar la entrega.

## Entregas 2.x

1. Ejecutar la compilación, las pruebas y la publicación del README. No hay migración SQL adicional a las dos existentes. Validar que la publicación solo contiene configuración pública con marcadores y que la fuente, el SVG, el WebP, `lab.css`, `lab.js` y las fuentes de los íconos están presentes.
2. Comprimir la publicación y comparar el SHA-256 tras transferirla. Extraer en un directorio nuevo dentro de `/home/fdcom/apps/dnsmanager/releases`, propiedad de `fdcom`, modo 0700. Proteger `appsettings.json` con 0600. Conservar la ruta anterior de `current` para poder revertir.
3. Probar la candidata con Entra antes del cambio de enlace. Para el control privado se puede usar una unidad transitoria de `systemd-run` con `User=fdcom`, `UMask=0077`, tiempo de vida limitado, directorio de trabajo de la nueva entrega y el mismo `EnvironmentFile` leído por systemd. Usar un socket Unix dentro del directorio privado en lugar de un puerto compartido. Pasar la dirección del socket en `--urls=http://unix:/ruta/privada/lab.sock`. Con `curl --unix-socket`, enviar el host canónico y `X-Forwarded-Proto: https`. Nunca dirigir el proxy público al socket de prueba.
4. Si se realiza la prueba de escritura con una identidad sintética, usar exclusivamente otra instancia privada temporal y configurar el proveedor de prueba solo en ese proceso. Confirmar que no existan los nombres ni descendientes antes de crearlos. Probar A, CNAME, TXT, MX y NS. Verificar las respuestas autoritativas. Quitar los registros temporales mediante la aplicación, comprobar todas las páginas de Cloudflare y confirmar que no queden filas de esa prueba en `Domains`, `DomainNameservers` ni `Records`. Detener la unidad, retirar el socket y verificar Entra en el proceso público.
5. Cambiar el enlace `current` de forma atómica y reiniciar `dnsmanager`. Comprobar `systemctl status dnsmanager`, la salud pública con 200, redirección de HTTP a HTTPS, recursos estáticos y los desafíos de `/Search` y `/Domain/My` con 302 hacia Entra y retorno a `https://dnsmanager.federicod.com/signin-oidc`. Evitar registrar cabeceras con cookies o parámetros de sesión. Ante un fallo, restaurar el enlace anterior y reiniciar el servicio.
6. En [la guía](https://dnsmanager.federicod.com/#guia), comprobar el orden de Windows CMD, PowerShell y Mac/Linux y que el cambio de registro mantenga la consola seleccionada. Se puede probar la guía sin iniciar sesión ni crear registros.
7. Para la versión 2.2, probar con las vistas de muestra o con registros propios. En **Mis subdominios** y **Administrar**, copiar para las cuatro opciones y pegar en un editor. Comprobar el tipo y el nombre absoluto de la fila, la coincidencia entre Mac y Linux y la consulta NS de las delegaciones. Verificar la selección después de filtrar, ordenar y cambiar de página.
