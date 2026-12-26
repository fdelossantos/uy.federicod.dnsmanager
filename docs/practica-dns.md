# Práctica de DNS para la Facultad de Ingeniería

El objetivo es que cada estudiante pueda explicar qué se publica, consultar la respuesta y retirar sus datos. No hace falta comprar un dominio ni contratar alojamiento. El laboratorio lo mantienen docentes de los cursos participantes de Universidad ORT Uruguay.

## Antes de la clase

Compartí la [guía interactiva](https://dnsmanager.federicod.com/#guia) y la [autoevaluación](https://dnsmanager.federicod.com/#ejercicios). Los nombres bajo `.example` y las respuestas de la guía son ficticios. La dirección IPv4 del ejemplo pertenece al espacio de documentación de [RFC 5737](https://www.rfc-editor.org/rfc/rfc5737.html). Para esta parte no se necesita cuenta. Cada estudiante puede repetir los cinco casos sin que se guarden resultados.

Si vas a hacer la práctica pública, definí un destino autorizado para el curso. Podés reutilizar una IPv4 o un nombre DNS de infraestructura docente existente. El mismo destino puede servir para varios grupos si la consigna es observar la resolución. La publicación de DNS por sí sola no configura un sitio web, un certificado ni una casilla de correo.

## Compará la misma consulta en tres consolas

En la [guía interactiva](https://dnsmanager.federicod.com/#guia), elegí **A**. El carrusel abre en **Windows CMD**. Pulsá el nombre de otra consola, usá las flechas o deslizá el ejemplo en el celular. Al cambiar de tipo de registro se conserva la consola elegida.

| Consola | Comando de ejemplo | Dónde buscar la respuesta |
| --- | --- | --- |
| Windows CMD | `nslookup -type=A web.grupo7.example` | En `Address`, junto al nombre consultado. |
| PowerShell en Windows | `Resolve-DnsName -Name web.grupo7.example -Type A \| Format-List Name,IPAddress` | En el campo `IPAddress`. |
| Mac/Linux | `dig web.grupo7.example A +short` | En la línea con la dirección IPv4. |

Pedí al grupo que ubique `192.0.2.10` en las tres respuestas. Después, elegí **MX** y compará cómo se muestra la prioridad `10`. ¿Cómo distinguirías la prioridad del nombre del servidor de correo en cada consola?

Los ejemplos muestran solo la parte relevante de la respuesta. Para probar un comando en tu equipo, reemplazá el nombre bajo `.example` por el nombre completo de un registro que hayas publicado en la práctica. Los comandos de referencia están documentados en las guías de [nslookup](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/nslookup), [Resolve-DnsName](https://learn.microsoft.com/en-us/powershell/module/dnsclient/resolve-dnsname?view=windowsserver2025-ps) y [dig](https://bind9.readthedocs.io/en/latest/manpages.html).

## Cómo copiar una consulta de tu subdominio

Desde [Mis subdominios](https://dnsmanager.federicod.com/Domain/My) podés consultar el registro base. En **Administrar** encontrás una consulta por registro alojado. Si delegaste el subdominio, una sola consulta NS pide el conjunto de servidores.

En la columna **Consulta DNS** elegí **Windows CMD**, **PowerShell**, **Mac** o **Linux** y pulsá **Copiar**. Pegá el comando en la consola que elegiste. Conservá el punto final del nombre para que se consulte el nombre completo. Sin JavaScript, abrí **Ver consultas** y copiá el texto manualmente.

Mac y Linux comparten la pestaña de la guía porque usan el mismo comando [`dig` en Terminal](https://support.apple.com/en-om/guide/deployment/depe6ded0780/web). La guía de PowerShell usa `Format-List` para destacar algunos campos. Al copiar una consulta real se conserva la salida completa de `Resolve-DnsName`.

## Práctica guiada

1. Iniciá sesión con la cuenta institucional. En [Buscar](https://dnsmanager.federicod.com/Search), escribí una etiqueta de grupo sin nombres propios ni números de estudiante. Elegí una zona disponible.
2. Elegí **Administrar en DNS Manager**. Si el docente dio una IPv4, elegí **A**. Si dio un nombre completo, elegí **CNAME**. Confirmá el destino antes de registrar. El registro base queda protegido.
3. Entrá en **Mis subdominios → Administrar**. Agregá un TXT de nombre `prueba` y contenido `hola-dns`. El valor queda público. Nunca ingreses claves, contraseñas ni datos personales.
4. En la fila de ese TXT, elegí tu consola y pulsá **Copiar**. Ejecutá la consulta en tu equipo. Identificá el nombre consultado en el comando y buscá `hola-dns` en la respuesta. Compará con otro equipo si está permitido en la red del curso.
5. Eliminá el TXT y repetí la consulta. Una caché puede seguir mostrando la respuesta anterior durante un tiempo. El resultado esperado después de renovarse la caché es que ya no aparezca ese TXT.
6. Si terminó la práctica, eliminá tu subdominio desde el laboratorio. La operación elimina también sus registros descendientes. Comprobá que haya desaparecido de tu lista.

## Para profundizar

- **Alias**. Creá un CNAME en `www` con un destino proporcionado por el curso. Compará consultar el alias con consultar su destino. Un CNAME base admite descendientes, pero no otros valores en ese mismo nombre.
- **Correo**. Si el curso dispone de servidores de prueba, compará dos MX con prioridades distintas. El valor numérico más bajo tiene preferencia.
- **Delegación**. Reservá otro nombre en modo **Delegar** solo si el docente ya preparó servidores externos para la zona. Compará quién responde antes y después de la delegación. Los registros dentro de la zona delegada se gestionan en el proveedor externo y deben limpiarse allí.

Para cerrar, pedí a cada grupo que explique qué resolvería una consulta sin abrir el navegador, qué parte dependió del proveedor DNS y qué observaría mientras una respuesta anterior siga en caché.
