# Revisión y corrección de errores — Sistema de Reservas de Salas (Caso 2)

**Curso:** SC-701 Programación Avanzada Web (.NET)  
**Estudiante:** Héctor Méndez  

---

## Cómo probé el sistema
Para revisar la aplicación arranqué el proyecto `Reservas.Web` en `http://localhost:5280` después de configurar las claves en `User Secrets`. Primero la probé como un usuario normal entrando con `ana@reservas.local`: revisé las salas disponibles, intenté hacer una reserva en un horario libre, volví a la lista de mis reservas para ver si aparecía y probé reservar una misma sala en horarios que chocaban o que ya habían pasado.

Después probé el sistema pensando en cómo alguien podría aprovecharse de fallos o saltarse controles: intenté entrar a rutas de administrador usando la cuenta de estudiante, cambiar el ID en la URL para ver o cancelar reservas de `luis@reservas.local`, mandar campos extra en el formulario de crear reserva, revisar qué salía en la consola al iniciar sesión y probar redirecciones en el login.

---

## Errores encontrados y corregidos

### 1. Las reservas creadas desaparecían al recargar
* **Dónde estaba:** `Reservas.Datos/RegistroDatos.cs`
* **Qué estaba mal:** El repositorio `IRepositorioReservas` estaba registrado con `AddTransient`. Como los datos viven en una lista en memoria, cada petición creaba una lista nueva y vacía.
* **Qué podía pasar:** Un usuario hacía su reserva, le salía el mensaje de confirmación, pero al entrar a "Mis reservas" no aparecía nada y otra persona podía volver a reservar la misma sala a la misma hora.
* **Cómo lo corregí:** Cambié el registro a `AddSingleton` para que la lista en memoria se mantenga viva mientras la aplicación esté corriendo.

### 2. Contraseñas de prueba escritas en `appsettings.json`
* **Dónde estaba:** `Reservas.Web/appsettings.json`
* **Qué estaba mal:** Las claves `ClaveAdmin` y `ClaveEstudiante` venían escritas en texto plano dentro del archivo de configuración del proyecto, aunque el `README.md` indicaba que debían manejarse con `User Secrets`.
* **Qué podía pasar:** Cualquier persona con acceso al repositorio podía leer las contraseñas en claro y entrar como administrador sin tener acceso al entorno local.
* **Cómo lo corregí:** Eliminé la sección `Semilla` con las claves de `appsettings.json` para que solo se lean desde `User Secrets`.

### 3. La contraseña se imprimía en la consola al iniciar sesión
* **Dónde estaba:** `Reservas.Web/Controllers/CuentaController.cs`
* **Qué estaba mal:** En la acción `Ingresar`, el `_logger.LogInformation` estaba registrando tanto el correo como `vm.Clave` en texto plano.
* **Qué podía pasar:** Cualquiera que revisara la salida de la consola o los archivos de logs del servidor podía ver las contraseñas reales de los usuarios cuando iniciaban sesión.
* **Cómo lo corregí:** Quité `vm.Clave` del mensaje del logger y dejé únicamente el correo del usuario que intenta ingresar.

### 4. El controlador no pasaba por la capa de Flujo y permitía modificar campos indebidos (*Overposting*)
* **Dónde estaba:** `Reservas.Web/Controllers/ReservasController.cs`, `Reservas.Web/Views/Reservas/Crear.cshtml`, `Reservas.Abstracciones/Contratos.cs` y `Reservas.Flujo/ServicioReservas.cs`
* **Qué estaba mal:** `ReservasController` inyectaba directo los repositorios de `Datos` saltándose `Flujo`. Además, el `POST` de `Crear` recibía directo la entidad `Reserva` sin validar `ModelState.IsValid`, permitiendo que si alguien mandaba `UsuarioCorreo` o `Estado` en la petición, el sistema los aceptara.
* **Qué podía pasar:** Un estudiante podía alterar la petición HTTP para crear reservas a nombre de `admin@reservas.local` o de otro compañero, o mandar formularios incompletos con motivos vacíos.
* **Cómo lo corregí:** Creé el método `Crear` en `IServicioReservas` / `ServicioReservas` recibiendo `NuevaReservaDto`, cambié el formulario y el controlador para usar `NuevaReservaVm`, activé la validación con `ModelState.IsValid` y tomé el correo siempre desde la sesión autenticada.

### 5. Reglas de negocio rotas al reservar (traslapes, fechas pasadas y sala en mantenimiento)
* **Dónde estaba:** `Reservas.Flujo/ServicioReservas.cs` (antes en `ReservasController.cs`)
* **Qué estaba mal:** La validación de traslapes solo revisaba si la hora de inicio caía dentro de otra reserva (`reserva.Inicio >= r.Inicio && reserva.Inicio < r.Fin`), pero no detectaba si la nueva reserva empezaba antes y terminaba después o en medio de otra. Tampoco validaba que `Fin > Inicio`, que la fecha no estuviera en el pasado ni que la sala estuviera activa (la Sala 4 está en mantenimiento).
* **Qué podía pasar:** Dos personas podían reservar la misma sala en horarios cruzados, crear reservas con fechas viejas o reservar el Auditorio mientras está cerrado por mantenimiento.
* **Cómo lo corregí:** Pasé toda la validación a `ServicioReservas.Crear` usando `TimeProvider` para rechazar fechas pasadas, comprobando `Fin > Inicio`, verificando que la sala exista y tenga `Activa == true`, y aplicando la fórmula completa de traslape (`nuevo.Inicio < existente.Fin && nuevo.Fin > existente.Inicio`) dentro de un `lock`.

### 6. Un estudiante podía entrar al panel de administrador por URL
* **Dónde estaba:** `Reservas.Web/Controllers/AdminController.cs`
* **Qué estaba mal:** El enlace en el menú estaba oculto para estudiantes, pero el controlador `AdminController` no tenía ningún atributo de autorización por rol.
* **Qué podía pasar:** Cualquier estudiante autenticado podía escribir `/Admin/Reservas` directo en el navegador, ver las reservas de todos los usuarios y cancelarlas.
* **Cómo lo corregí:** Agregué `[Authorize(Roles = "Admin")]` a `AdminController` para bloquear el acceso en el servidor a cualquiera que no tenga rol de administrador.

### 7. Cualquier usuario podía ver o cancelar reservas de otros (IDOR) y los IDs inexistentes daban error 500
* **Dónde estaba:** `Reservas.Flujo/ServicioReservas.cs`, `Reservas.Abstracciones/Contratos.cs` y `Reservas.Web/Controllers/ReservasController.cs`
* **Qué estaba mal:** `Detalle(id)` y `Cancelar(id)` buscaban la reserva solo por su número de `Id` sin comprobar si pertenecía al usuario que tenía la sesión abierta. Además, si el `Id` no existía, `Detalle` intentaba mapear un `null` y lanzaba `NullReferenceException`.
* **Qué podía pasar:** Cambiando el número en la URL (`/Reservas/Detalle/1` o haciendo `POST` a `/Reservas/Cancelar/1`), un estudiante podía espiar o cancelar las reservas de sus compañeros, o botar la vista con error 500 al poner un ID inventado.
* **Cómo lo corregí:** Actualicé `Obtener` y `Cancelar` en `ServicioReservas` para verificar primero si la reserva existe (lanzando `NoEncontradoException` -> `404 NotFound`) y luego validar que el correo coincida con el dueño o que el usuario sea `Admin` (lanzando `AccesoDenegadoException` -> `Forbid()`).

### 8. Redirección abierta (`Open Redirect`) en el inicio de sesión
* **Dónde estaba:** `Reservas.Web/Controllers/CuentaController.cs`
* **Qué estaba mal:** Después de validar el usuario y la contraseña, el login hacía `return Redirect(vm.ReturnUrl)` sin revisar si la dirección pertenecía al mismo sitio.
* **Qué podía pasar:** Un atacante podía mandar un enlace de inicio de sesión con un `ReturnUrl` apuntando a una página externa falsa para engañar al usuario después de autenticarse.
* **Cómo lo corregí:** Agregué la validación `Url.IsLocalUrl(vm.ReturnUrl)` antes de redirigir; si no es una ruta local, redirige al inicio (`Salas/Index`).

### 9. Página de errores detallados activada siempre
* **Dónde estaba:** `Reservas.Web/Program.cs`
* **Qué estaba mal:** `app.UseDeveloperExceptionPage()` estaba configurado de forma fija sin comprobar si la aplicación estaba corriendo en desarrollo o en producción.
* **Qué podía pasar:** Si ocurría una excepción no controlada en producción, el sistema mostraba en pantalla todo el *stack trace*, rutas internas y detalles del código al usuario final.
* **Cómo lo corregí:** Condicioné `app.UseDeveloperExceptionPage()` a `app.Environment.IsDevelopment()` y configuré `app.UseExceptionHandler("/Home/Error")` para los demás entornos.

---

## Hallazgo adicional identificado (pendiente de mejora)

### Hash de contraseñas sin *salt* (SHA-256 simple)
* **Dónde estaba:** `Reservas.Abstracciones/HasherClave.cs`
* **Qué está mal:** Actualmente las contraseñas se hashean usando `SHA256` directo sin un *salt* aleatorio por usuario ni iteraciones (como PBKDF2), por lo que dos usuarios con la misma clave generan exactamente el mismo hash.
* **Por qué quedó pendiente:** Lo detecté al revisar cómo se guardaban los usuarios semilla, pero al intentar cambiar el algoritmo a PBKDF2 con *salt* me afectaba el formato de verificación con los datos en memoria y preferí no tocar esa parte para no arriesgar el inicio de sesión antes de la entrega.
