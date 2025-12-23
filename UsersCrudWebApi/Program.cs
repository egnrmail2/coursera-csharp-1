using System.Security.Claims;

var builder = WebApplication.CreateBuilder(args);

// Servicios
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Configurar logging
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Logging.AddDebug();

var app = builder.Build();

var logger = app.Logger;

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Middleware personalizado 1 - Request Timing y Logging
app.Use(async (context, next) =>
{
    var startTime = DateTime.UtcNow;
    var requestId = Guid.NewGuid().ToString()[..8];

    logger.LogInformation(
        "[{RequestId}] {Method} {Path} iniciado",
        requestId,
        context.Request.Method,
        context.Request.Path
    );

    await next();

    var elapsed = DateTime.UtcNow - startTime;
    logger.LogInformation(
        "[{RequestId}] Completado en {ElapsedMs}ms - Status: {StatusCode}",
        requestId,
        elapsed.TotalMilliseconds,
        context.Response.StatusCode
    );
});

// Middleware personalizado 2 - Autenticación simple con API Key
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value?.ToLower();

    // Rutas públicas
    if (path == "/" || path == "/health")
    {
        await next();
        return;
    }

    // Validar API Key en header
    if (!context.Request.Headers.TryGetValue("X-API-Key", out var apiKey))
    {
        logger.LogWarning("Request sin API Key a {Path}", context.Request.Path);
        context.Response.StatusCode = 401;
        await context.Response.WriteAsJsonAsync(new { error = "API Key requerida" });
        return;
    }

    // Validar API Key (en producción esto vendría de BD o configuración)
    var validKeys = new Dictionary<string, string>
    {
        { "admin-key-123", "Admin" },
        { "user-key-456", "User" }
    };

    if (!validKeys.TryGetValue(apiKey!, out var rol))
    {
        logger.LogWarning("API Key inválida: {ApiKey}", apiKey);
        context.Response.StatusCode = 403;
        await context.Response.WriteAsJsonAsync(new { error = "API Key inválida" });
        return;
    }

    // Agregar información del usuario al contexto
    context.Items["UserRole"] = rol;
    logger.LogInformation("Request autenticado con rol: {Rol}", rol);

    await next();
});

// Datos en memoria
var usuarios = new List<Usuario>
{
    new Usuario { Id = 1, Nombre = "Admin", Email = "admin@test.com", Rol = "Admin" },
    new Usuario { Id = 2, Nombre = "Juan", Email = "juan@test.com", Rol = "User" }
};

// Endpoints
app.MapGet("/", () => "API de Usuarios - v1.0");

app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTime.UtcNow }));

app.MapGet("/usuarios", (HttpContext context) =>
{
    logger.LogInformation("Consultando todos los usuarios");
    return Results.Ok(usuarios);
});

app.MapGet("/usuarios/{id}", (int id) =>
{
    logger.LogInformation("Consultando usuario ID: {Id}", id);

    var usuario = usuarios.FirstOrDefault(u => u.Id == id);

    if (usuario == null)
    {
        logger.LogWarning("Usuario {Id} no encontrado", id);
        return Results.NotFound(new { mensaje = "Usuario no encontrado" });
    }

    return Results.Ok(usuario);
});

app.MapPost("/usuarios", (CrearUsuarioRequest request, HttpContext context) =>
{
    logger.LogInformation("Creando usuario: {Email}", request.Email);

    if (usuarios.Any(u => u.Email == request.Email))
    {
        logger.LogWarning("Email duplicado: {Email}", request.Email);
        return Results.BadRequest(new { mensaje = "El email ya existe" });
    }

    var nuevoUsuario = new Usuario
    {
        Id = usuarios.Any() ? usuarios.Max(u => u.Id) + 1 : 1,
        Nombre = request.Nombre,
        Email = request.Email,
        Rol = request.Rol ?? "User"
    };

    usuarios.Add(nuevoUsuario);

    logger.LogInformation("Usuario {Id} creado exitosamente", nuevoUsuario.Id);

    return Results.Created($"/usuarios/{nuevoUsuario.Id}", nuevoUsuario);
});

app.MapPut("/usuarios/{id}", (int id, ActualizarUsuarioRequest request) =>
{
    logger.LogInformation("Actualizando usuario {Id}", id);

    var usuario = usuarios.FirstOrDefault(u => u.Id == id);

    if (usuario == null)
    {
        logger.LogWarning("Usuario {Id} no encontrado para actualizar", id);
        return Results.NotFound(new { mensaje = "Usuario no encontrado" });
    }

    usuario.Nombre = request.Nombre ?? usuario.Nombre;
    usuario.Email = request.Email ?? usuario.Email;
    usuario.Rol = request.Rol ?? usuario.Rol;

    logger.LogInformation("Usuario {Id} actualizado", id);

    return Results.Ok(usuario);
});

app.MapDelete("/usuarios/{id}", (int id) =>
{
    logger.LogInformation("Eliminando usuario {Id}", id);

    var usuario = usuarios.FirstOrDefault(u => u.Id == id);

    if (usuario == null)
    {
        logger.LogWarning("Usuario {Id} no encontrado para eliminar", id);
        return Results.NotFound(new { mensaje = "Usuario no encontrado" });
    }

    usuarios.Remove(usuario);

    logger.LogInformation("Usuario {Id} eliminado", id);

    return Results.NoContent();
});

app.Run();

// Modelos
public class Usuario
{
    public int Id { get; set; }
    public required string Nombre { get; set; }
    public required string Email { get; set; }
    public required string Rol { get; set; }
}

public record CrearUsuarioRequest(string Nombre, string Email, string? Rol);

public record ActualizarUsuarioRequest(string? Nombre, string? Email, string? Rol);