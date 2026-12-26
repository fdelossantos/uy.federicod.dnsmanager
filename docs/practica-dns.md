# Práctica de DNS para la Facultad de Ingeniería

El objetivo es que cada estudiante pueda explicar qué se publica, consultar la respuesta y retirar sus datos. No hace falta comprar un dominio ni contratar alojamiento. El laboratorio lo mantienen docentes de los cursos participantes de Universidad ORT Uruguay.

## Antes de la clase

Compartí la [guía interactiva](https://dnsmanager.federicod.com/#guia) y la [autoevaluación](https://dnsmanager.federicod.com/#ejercicios). Los nombres bajo `.example` y las respuestas de la guía son ficticios. La dirección IPv4 del ejemplo pertenece al espacio de documentación de [RFC 5737](https://www.rfc-editor.org/rfc/rfc5737.html). Para esta parte no se necesita cuenta. Cada estudiante puede repetir los cinco casos sin que se guarden resultados.

Si vas a hacer la práctica pública, definí un destino autorizado para el curso. Podés reutilizar una IPv4 o un nombre DNS de infraestructura docente existente. El mismo destino puede servir para varios grupos si la consigna es observar la resolución. La publicación de DNS por sí sola no configura un sitio web, un certificado ni una casilla de correo.

## Práctica guiada

1. Iniciá sesión con la cuenta institucional. En [Buscar](https://dnsmanager.federicod.com/Search), escribí una etiqueta de grupo sin nombres propios ni números de estudiante. Elegí una zona disponible.
2. Elegí **Administrar en DNS Manager**. Si el docente dio una IPv4, elegí **A**. Si dio un nombre completo, elegí **CNAME**. Confirmá el destino antes de registrar. El registro base queda protegido.
3. Entrá en **Mis subdominios → Administrar**. Agregá un TXT de nombre `prueba` y contenido `hola-dns`. El valor queda público. Nunca ingreses claves, contraseñas ni datos personales.
4. En la fila de ese TXT, elegí **Copiar consulta** y pegala en una terminal que tenga `nslookup`. Identificá el servidor que respondió, el nombre consultado y el valor devuelto. Compará con otro equipo si está permitido en la red del curso.
5. Eliminá el TXT y repetí la consulta. Una caché puede seguir mostrando la respuesta anterior durante un tiempo. El resultado esperado después de renovarse la caché es que ya no aparezca ese TXT.
6. Si terminó la práctica, eliminá tu subdominio desde el laboratorio. La operación elimina también sus registros descendientes. Comprobá que haya desaparecido de tu lista.

## Para profundizar

- **Alias**. Creá un CNAME en `www` con un destino proporcionado por el curso. Compará consultar el alias con consultar su destino. Un CNAME base admite descendientes, pero no otros valores en ese mismo nombre.
- **Correo**. Si el curso dispone de servidores de prueba, compará dos MX con prioridades distintas. El valor numérico más bajo tiene preferencia.
- **Delegación**. Reservá otro nombre en modo **Delegar** solo si el docente ya preparó servidores externos para la zona. Compará quién responde antes y después de la delegación. Los registros dentro de la zona delegada se gestionan en el proveedor externo y deben limpiarse allí.

Para cerrar, pedí a cada grupo que explique qué resolvería una consulta sin abrir el navegador, qué parte dependió del proveedor DNS y qué observaría mientras una respuesta anterior siga en caché.
