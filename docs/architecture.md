# Arquitectura y decisiones de diseno

## Objetivo

DNS Manager ofrece un laboratorio de DNS con nombres publicos reales. Los estudiantes pueden experimentar con resolucion, registros y delegacion sin asumir el costo ni la administracion de un dominio propio.

El recurso que se asigna a cada estudiante es un subdominio bajo una zona compartida. La aplicacion administra actualmente:

- `tda.lat`
- `marketplace.uy`
- `therealcake.com`

## Flujo funcional

1. El usuario inicia sesion con su identidad institucional de Entra ID.
2. Busca una etiqueta de subdominio en las zonas habilitadas.
3. La aplicacion consulta Cloudflare para determinar si ya existe un registro A, CNAME o NS con ese nombre y controla el limite operativo de 200 registros por zona.
4. El usuario elige uno de dos modelos:
   - `Hosted`: el usuario elige un registro base A o CNAME y luego puede administrar registros A, CNAME, TXT y MX bajo el subdominio.
   - `Delegated`: se crean registros NS para entregar la resolucion del subdominio a nameservers indicados por el usuario.
5. MariaDB relaciona la registracion con `User.Identity.Name` y conserva metadatos de dominios, nameservers y registros.
6. Al eliminar una registracion, la aplicacion busca en Cloudflare el nombre base y sus descendientes, elimina esos registros y limpia los metadatos locales.

## Limites de responsabilidad

Cloudflare es la autoridad para el estado DNS publicado. MySQL/MariaDB no reemplaza a Cloudflare ni actua como servidor DNS: mantiene la lista de zonas que la aplicacion puede ofrecer y el contexto necesario para presentar y administrar las registraciones de los usuarios.

La identidad institucional se usa como identificador de cuenta. La interfaz enumera los dominios asociados a ese identificador y las operaciones deben conservar esa relacion al evolucionar el codigo.

## Decisiones de diseno

### Subdominios sobre zonas compartidas

Se eligieron subdominios en zonas existentes porque el objetivo es practicar DNS, no implementar un registrar. Esto mantiene el servicio gratuito para estudiantes y permite que los cambios sean visibles en Internet mediante DNS autoritativo real.

### Zonas habilitadas desde MariaDB

La tabla `Zones` contiene los Zone IDs y el indicador `Enabled`. La aplicacion no publica automaticamente todas las zonas accesibles con el token. Esta lista explicita limita el alcance funcional y permite habilitar o deshabilitar una zona sin modificar codigo.

### Dos modos de aprendizaje

`Hosted` permite practicar registros individuales desde la aplicacion. Su registro base puede ser A, para publicar una direccion IPv4, o CNAME, para apuntar a un hostname entregado por otra plataforma. `Delegated` permite practicar autoridad DNS y nameservers externos. Ambos modelos comparten la misma reserva de nombre, pero generan configuraciones distintas en Cloudflare.

El registro base A o CNAME creado para un dominio `Hosted` queda bloqueado contra borrado individual. Para retirarlo se elimina la registracion completa; esto evita dejar un dominio alojado sin su registro principal por accidente. Un CNAME base no puede coexistir con otros registros en el mismo nombre, aunque el usuario puede administrar registros en nombres descendientes.

Para reducir errores de transcripcion, los nombres de registros descendientes se normalizan desde cualquiera de estas formas: etiqueta corta (`_validation`), nombre relativo que ya incluye el dominio reservado (`_validation.misitioweb`) o FQDN completo (`_validation.misitioweb.tda.lat.`). El punto final es opcional. Los targets CNAME deben ser nombres DNS completos, pero tambien aceptan punto final y `_` en las etiquetas, necesarios para validaciones de servicios como AWS ACM. No se infiere un dominio para un target CNAME incompleto porque eso podria publicar un destino distinto al indicado por el proveedor.

### Cloudflare como estado efectivo y MariaDB como metadatos

Las lecturas de registros se contrastan con Cloudflare, incluyendo paginacion cuando corresponde. Las tablas locales permiten asociar recursos con usuarios y conservar metadatos, pero algunas sincronizaciones son deliberadamente `best-effort`: una falla local no debe presentarse como si hubiera revertido automaticamente un cambio que Cloudflare ya acepto.

La integracion usa `CloudFlare.Client` para operaciones habituales y REST directo para recorridos paginados, conteos y eliminacion de arboles de nombres. Cualquier refactor debe preservar paginacion y filtrado por el FQDN base.

### Token de cuenta con privilegio minimo

Produccion utiliza un **Account Owned API Token** limitado a lectura de zonas y edicion DNS sobre las tres zonas del laboratorio. Puede estar restringido por IP. El secreto se inyecta mediante configuracion externa y nunca forma parte del artefacto publicado. La gestion detallada esta en [cloudflare-account-token.md](cloudflare-account-token.md).

### Entra ID como frontera de acceso

La aplicacion aplica una politica global que exige usuario autenticado. En produccion utiliza OpenID Connect con el tenant `fi365.ort.edu.uy`; solamente la portada, la pagina de error y `/healthz` admiten acceso anonimo.

Existe un handler de autenticacion simple controlado por configuracion para smoke tests sin una cuenta universitaria. Es una herramienta operativa temporal, no una alternativa productiva.

### MVC renderizado en servidor

Se mantuvo ASP.NET Core MVC porque el producto consiste en formularios, validacion, acciones y vistas renderizadas en servidor. La separacion actual deja la orquestacion HTTP en controladores y las operaciones DNS/persistencia en el proyecto de logica.

### MySQL/MariaDB y SQL explicito

La aplicacion fue migrada desde SQL Server a una base compatible con MySQL/MariaDB para ejecutarse en AlmaLinux/cPanel. Se usa `MySqlConnector` con consultas parametrizadas, un esquema idempotente y migraciones incrementales bajo `schema/mysql/`. Produccion informo MySQL `8.0.46` el 2026-07-19; los scripts conservan compatibilidad con MariaDB. El proyecto historico `dnsmanagerdb` se conserva como referencia del origen, pero no define el esquema productivo actual.

### Kestrel detras de cPanel

Kestrel escucha solo en loopback y `systemd` mantiene el proceso. Apache/cPanel termina TLS, conserva el host y envia `X-Forwarded-Proto`; ASP.NET Core procesa forwarded headers antes de redireccion, autenticacion y generacion de URLs.

La redireccion HTTP a HTTPS se fuerza tambien en el virtual host publico. Las rutas ACME quedan exceptuadas para que AutoSSL pueda renovar el certificado sin intervencion.

## Restricciones a preservar

- El hostname productivo canonico es `dnsmanager.federicod.com`.
- La raiz `federicod.com` no aloja la aplicacion.
- Las zonas disponibles deben salir de `Zones` y no de una enumeracion irrestricta de la cuenta Cloudflare.
- El modo de autenticacion final de produccion debe ser siempre `Entra`.
- Los secretos deben permanecer fuera del repositorio y del publish output.
- La eliminacion de un dominio debe considerar tanto el FQDN base como sus registros descendientes.
- El limite de 200 registros por zona es una proteccion deliberada y no debe quitarse sin una decision operativa explicita.

## Actualización de dependencias del 24 de noviembre de 2026

La aplicación conserva el destino `net8.0`. Los paquetes de autenticación usan la última revisión 8.0.34 del framework y resuelven las dos bibliotecas JWT en 7.7.3. Se fija Azure.Identity 1.11.4 para incorporar las correcciones de identidad y resolver MSAL 4.61.3. Las referencias explícitas de caché y ASN.1 evitan restaurar dependencias transitivas de prepublicación con avisos de seguridad. MySqlConnector 2.6.2 conserva la integración con la base existente. La migración de .NET 8, cuyo soporte terminó el 10 de noviembre de 2026, requiere una entrega independiente.

## Versión 2.0 del laboratorio

Se conserva MVC en .NET 8 y el esquema de datos existente. La interfaz usa español de Uruguay y distingue dos recorridos.

- La portada pública muestra una guía de registros y cinco casos de autoevaluación. Razor produce los ejemplos de `_RecordExplorer` y `_Practice`. El navegador cambia de caso y explica las respuestas sin consultar DNS, guardar datos ni mandar eventos a otro servicio. Sin JavaScript se pueden leer todos los ejemplos y desplegar las soluciones.
- Para publicar cambios se requiere la cuenta institucional. La navegación usa las mismas rutas de búsqueda y dominios. `SearchViewModel` y `DomainRegistrationViewModel` comparten la validación de la etiqueta. Mostrar las zonas como vista previa evita confundir una búsqueda tentativa con una reserva. Se consultan las zonas habilitadas en paralelo y un fallo de una zona no invalida el resto. Si falla la comprobación del cupo, esa zona no se presenta como disponible. Antes de crear la registración se comprueba de nuevo.

`_ViewStart` usa `_LabLayout`. La plantilla histórica `_Layout` queda fuera de la compilación. El navegador solo carga los estilos y el script de la interfaz, Bootstrap Icons y la fuente variable Plus Jakarta Sans con licencia OFL incluida. La ilustración original generada para el laboratorio se entrega en WebP transparente y el símbolo de la marca en SVG. La composición se adapta al ancho disponible, respeta la preferencia de reducción de movimiento y mantiene los nombres y valores completos en pantallas angostas. Los controles de tabla ordenan, filtran y paginan en el navegador después de recuperar todas las páginas correspondientes de Cloudflare.

`Service` y `Domains` tienen alcance por petición. Las lecturas, los cambios de servidores y las eliminaciones comprueban el propietario en la tabla `Domains` con la identidad autenticada. Las operaciones sobre registros requieren el modo correspondiente. Si falla la eliminación de un registro en Cloudflare, se conserva la reserva para poder reintentar. Se mantiene el patrón POST, redirección y GET para cambios y se recuperan los datos del formulario de registro DNS tras un error.

La vista de administración muestra la prioridad MX recibida de Cloudflare. Solo se construye una consulta `nslookup` para tipos admitidos y nombres completos validados. Los valores TXT y destinos no forman parte del comando. La aplicación copia el texto cuando el estudiante lo pide y nunca ejecuta comandos en su equipo.

Se actualizaron `Microsoft.Identity.Web` y `Microsoft.Identity.Web.UI` a 3.16.0, línea corregida según el [aviso de Microsoft Identity Web](https://github.com/advisories/GHSA-699m-v2jh-245p), junto con las dependencias PKCS y XML de .NET 8. No se usa el cliente de API delegada y se quitó su referencia. El desafío de Entra sigue usando `id_token` y el mismo callback. El cambio de versión mayor del runtime sigue siendo independiente de esta entrega.

## Consultas de ejemplo en la versión 2.1

`_RecordExplorer` define un `DnsQueryExample` por tipo de registro. A partir del mismo nombre, valor y prioridad, el modelo genera las respuestas abreviadas de `nslookup`, `Resolve-DnsName` y `dig`. La vista parcial `_QueryCarousel` presenta los comandos y las respuestas como texto seleccionable. La portada sigue sin ejecutar consultas ni depender de los datos del usuario.

El orden inicial es Windows CMD, PowerShell y Linux. Sin JavaScript las tres versiones se leen en ese orden. Con JavaScript, `initQueryCarousels` en `lab.js` conserva la consola elegida al cambiar de registro durante la visita. El avance es manual para dar tiempo a comparar los valores. Los botones, el teclado y el gesto horizontal cambian la selección. La posición se anuncia con `role="status"`, las diapositivas inactivas quedan fuera de la navegación con `inert` y la animación respeta la preferencia de movimiento reducido.

## Selección de consola en la versión 2.2

La guía agrupa Mac y Linux porque ambos usan `dig +short`. Las vistas de gestión ofrecen cuatro opciones separadas para que cada estudiante elija su sistema. `My` usa el tipo del registro base de la cuenta, `Manage` usa el tipo y nombre de cada registro y `_Nameservers` consulta una vez el conjunto NS del subdominio. Se reutilizan los datos de las vistas sin añadir lecturas a Cloudflare ni cambios de esquema.

`DomainManagementViewModel.LookupCommands` valida el tipo y normaliza el nombre completo antes de crear `DnsLookupCommands`. Los comandos usan el nombre absoluto con un punto final. Solo se interpolan ese nombre y el tipo admitido. La prioridad, el contenido y los destinos quedan fuera del texto copiado.

La vista parcial `_QueryCopy` ofrece los tres comandos como texto desplegable. `initQueryCopy` los lee y habilita un selector independiente por fila con Windows CMD como opción inicial. El filtro y el ordenamiento solo usan las columnas de datos. Las selecciones permanecen en las filas al paginar, ordenar o filtrar. La aplicación escribe en el portapapeles al pulsar **Copiar** y ofrece copia manual si el navegador deniega el acceso.

## Seguridad de MySqlConnector en la versión 2.2.1

El 27 de diciembre de 2026 se actualizó la referencia directa de la capa de lógica de `MySqlConnector 2.6.2` a [3.1.0](https://mysqlconnector.net/overview/version-history/). El mantenedor incluye 2.6.2 en los rangos afectados por tres avisos publicados el 25 de diciembre. La auditoría de NuGet todavía no los señaló al revisar esa versión.

- [GHSA-7mx5-fvfm-f6jj](https://github.com/mysql-net/MySqlConnector/security/advisories/GHSA-7mx5-fvfm-f6jj) afecta la validación diferida de certificados con `VerifyCA` o `VerifyFull`.
- [GHSA-w59r-f6h9-v29h](https://github.com/mysql-net/MySqlConnector/security/advisories/GHSA-w59r-f6h9-v29h) afecta la validación del certificado del servidor al configurar `SslCa`.
- [GHSA-jx6c-6rxp-3j2m](https://github.com/mysql-net/MySqlConnector/security/advisories/GHSA-jx6c-6rxp-3j2m) describe el riesgo de enviar credenciales de Windows al negociar GSSAPI con un servidor sin verificar.

La aplicación sigue en .NET 8 y conserva las consultas parametrizadas, el esquema y la configuración externa. El servicio Linux conecta con MySQL local mediante `SslMode=Preferred`. Ese modo permite TLS si el servidor lo ofrece y no verifica su identidad. La actualización corrige el conector sin cambiar la política de transporte. Para validar la identidad del servidor con `VerifyFull` se necesita un certificado confiable que coincida con el nombre de conexión. Ver las [opciones de conexión](https://mysqlconnector.net/connection-options/).
