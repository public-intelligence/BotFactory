# Bot Factory: Factoría de agentes de IA

[![Licencia: Apache 2.0](https://img.shields.io/badge/License-Apache_2.0-blue.svg)](LICENSE)

*Read this in English: [README.md](README.md)*

Plataforma de código abierto para crear, probar, publicar y operar **agentes de IA de voz y chat para instituciones públicas**, que responden con el conocimiento aprobado de cada institución. Bot Factory es el módulo de IA conversacional de [GovOS](https://publicintelligence.ai/es/govos), la infraestructura pública digital de código abierto del Center for Public Intelligence (CPI).

## Descripción y contexto

Bot Factory permite que las instituciones públicas creen, prueben, publiquen y operen asistentes conversacionales que responden las preguntas de la ciudadanía sobre los servicios del Estado, por texto y por voz.

**Qué hace.** El personal arma cada asistente con las fuentes aprobadas de la institución (documentos y páginas web), lo conecta a otros sistemas del Estado mediante herramientas de solo consulta y lo publica en una página pública de chat o como widget en el sitio web de la institución. Muchas instituciones comparten una sola plataforma, y cada una mantiene sus asistentes, conocimiento, conversaciones y llaves de proveedores separados de los de las demás. La plataforma es agnóstica al modelo: cada institución elige su modelo de lenguaje, su modelo de embeddings y sus servicios de voz, incluidos modelos abiertos que puede operar en su propia infraestructura.

**Contexto.** Bot Factory lo desarrolla y mantiene el Center for Public Intelligence (CPI), un laboratorio sin fines de lucro de investigación e implementación con sede en Santo Domingo, República Dominicana, como la capa de voz e inteligencia artificial (VOZ) de GovOS, una infraestructura pública digital abierta para los servicios del Estado descrita en el paper *The Operative Republic*. Se creó primero para servicios del gobierno de la República Dominicana y cualquier gobierno puede desplegarlo.

**Desafíos que aborda.**

- **Esfuerzos duplicados.** En lugar de que cada institución construya o compre su propio chatbot, las instituciones comparten una plataforma con estándares comunes.
- **Respuestas inventadas.** Un modo opcional de fuentes obligatorias hace que el asistente consulte las fuentes aprobadas antes de responder y elimina cifras, teléfonos, correos y enlaces que no estén en ellas.
- **Dependencia de un proveedor.** Los modelos y los servicios de voz son configuración, no código: una institución puede cambiar de proveedor o usar modelos abiertos sin rehacer sus asistentes.
- **Acceso para todas las personas.** El canal de voz permite preguntar hablando y escuchar la respuesta, no solo leyendo y escribiendo.
- **Supervisión.** Cada cambio de configuración queda auditado, y cada conversación guarda la telemetría de cada turno.

## Qué hace

- **Varias instituciones, una plataforma.** Cada consulta se filtra por institución.
- **Base de conocimiento.** Archivos `.txt` de hasta 5 MB y páginas web, que se indexan para que el asistente las busque.
- **Chat.** Las respuestas llegan en tiempo real desde el modelo configurado: cualquier endpoint compatible con OpenAI (por ejemplo Apertus mediante Public AI, vLLM u Ollama) o Google Gemini. El modelo puede usar herramientas: la búsqueda en el conocimiento y herramientas REST configurables.
- **Voz.** Las llamadas en el navegador usan LiveKit y el mismo motor de respuestas que el texto. La transcripción y la síntesis de voz pueden ser abiertas y autoalojadas o de ElevenLabs.
- **Acceso público.** Los asistentes publicados tienen una página pública de chat y un widget para incrustar, con tokens anónimos de corta duración y orígenes permitidos por asistente.
- **Panel de administración.** Gestiona asistentes, conocimiento, herramientas y la configuración de cada institución (proveedores de modelos y voz, llaves, mensajes y marca), y muestra el historial de conversaciones con su telemetría y consumo de tokens.

## Documentación

- Manual de usuario: [español](docs/Manual_Usuario_Bot_Factory.pdf) · [inglés](docs/User_Manual_Bot_Factory.pdf)
- [Casos de uso](docs/USE_CASES.md) (en inglés)
- Documentación técnica (en inglés): arquitectura, dependencias y estructura del repositorio en el [README](README.md), [guía de despliegue](deploy/DEPLOYMENT.md), [independencia de plataforma](docs/PLATFORM_INDEPENDENCE.md), [estándares](docs/STANDARDS.md), [inventario de datos](docs/DATA_INVENTORY.md) y [licencias de terceros](docs/THIRD_PARTY_LICENSES.md).

## Instalación

Los requisitos, las dependencias con sus versiones, los comandos para ejecutar Bot Factory en un equipo local y la guía de despliegue con Docker Compose están en inglés, en la sección [Getting started](README.md#getting-started) del README y en [deploy/DEPLOYMENT.md](deploy/DEPLOYMENT.md). Todos los paquetes se instalan desde registros públicos, sin credenciales privadas. Para operar la plataforma solo con componentes abiertos, use `docker-compose.open.yml`.

En producción, nunca active el proveedor de identidad de prueba (Fake-ID), que deja entrar a cualquier persona sin contraseña, y nunca suba secretos al repositorio: use variables de entorno o un archivo `.env` excluido de git.

## Cómo contribuir

- Las contribuciones se proponen con un pull request en GitHub contra la rama `development`. La guía completa está en [CONTRIBUTING.md](CONTRIBUTING.md) (en inglés).
- Todas las personas que participan siguen el [código de conducta](CODE_OF_CONDUCT.md).
- Las vulnerabilidades de seguridad se reportan según [SECURITY.md](SECURITY.md).
- Quién mantiene el proyecto y cómo se atienden los reportes: [MAINTAINERS.md](MAINTAINERS.md).

## Autores

Bot Factory lo desarrolla y mantiene el **Center for Public Intelligence (CPI)**. Se diseñó y construyó con la participación de:

| Nombre | Rol |
|---|---|
| Rainier Mallol | Arquitecto e ingeniero |
| José Ant. Cid Troncoso | Ingeniero principal |
| Willy Ovalle | Ingeniero |
| Winner Crespo | Ingeniero |

Mantenimiento: Rainier Mallol y José Cid.

Esta lista reconoce la participación en el diseño y desarrollo de Bot Factory. No otorga derechos de autor, propiedad, licencia ni ningún otro derecho sobre el software o su nombre. Todos los derechos pertenecen a los titulares indicados en la sección Licencia.

## Licencia

Copyright 2026 Rainier Christopher Domingo Mallol Cotes, Jean Antonio Garcia Periche y Melissa Michelle Muñoz Suro, cofundadores del Center for Public Intelligence (CPI).

Publicado bajo la [Licencia Apache, versión 2.0](LICENSE). Ver [`NOTICE`](NOTICE).

## Recursos adicionales

- [Página de la Factoría de agentes de IA](https://publicintelligence.ai/es/bot-factory)
- [Evidencias para el Estándar de Bienes Públicos Digitales y el catálogo Código para el Desarrollo del BID](https://publicintelligence.ai/es/bot-factory/dpg)
- [GovOS, la infraestructura pública digital de código abierto del CPI](https://publicintelligence.ai/es/govos)
- [Resumen de la solución GovOS](docs/GovOS_Solution_Overview.pdf) (en inglés)
