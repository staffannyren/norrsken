using System.Buffers;
using System.Collections;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace Pageside;

/// <summary>
/// A class whose methods run on the server when a page in C# calls them. The page takes it as a parameter after the view model,
/// and the server makes one for each call, with services from the app in its constructor.
/// </summary>
/// <remarks>
/// Anyone who can reach the app can call the methods that its pages use, with any arguments. What protects a page doesn't
/// protect them, so put <c>[Authorize]</c> on the class or the method. On a class it also protects what the class inherits, but
/// not when a page uses the class that it inherits from. During development, the log tells which methods have neither that nor
/// <c>[AllowAnonymous]</c>.
/// </remarks>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class ServerAttribute : Attribute;

/// <summary>A method on the server that a page calls. Generated code makes it.</summary>
/// <param name="address">Where it is, after <c>/pageside/</c>.</param>
/// <param name="type">The class that the page uses, marked <see cref="ServerAttribute"/>.</param>
/// <param name="method">The method, which the class can have inherited.</param>
/// <param name="run">Calls it, and returns what writes the result as JSON.</param>
/// <param name="takesFiles">Whether there can be files in its arguments.</param>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class ServerCall(
    string address, Type type, MethodInfo method, Func<object, object?[], Task<Action<Utf8JsonWriter>?>> run, bool takesFiles = false)
{
    // What the browser sends doesn't depend on the app's own settings for JSON.
    private static readonly JsonSerializerOptions s_read = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        Converters = { new FileConverter() },
    };

    private static readonly JsonWriterOptions s_write = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    private readonly Parameter[] _parameters = Parameter.Of(method);

    /// <summary>What the constructor can have besides services.</summary>
    private readonly Type[] _own = [.. new[] { typeof(HttpContext), typeof(ClaimsPrincipal) }
        .Where(own => type.GetConstructors().Any(c => c.GetParameters().Any(p => p.ParameterType == own)))];

    private ObjectFactory? _create;

    internal string Address => address;

    internal string Name => $"{type.Name}.{method.Name}";

    /// <summary>What is on the class and the method, such as <c>[Authorize]</c>.</summary>
    internal IEnumerable<object> Attributes => [.. type.GetCustomAttributes(inherit: true), .. method.GetCustomAttributes(inherit: true)];

    internal async Task AnswerAsync(HttpContext context)
    {
        // With files it is sent as a form. A form on another site can't send JSON, but it can send files. What it can't send is a header
        // of its own, and a script there has to ask the app first.
        var isForm = takesFiles && context.Request.ContentType?.StartsWith("multipart/form-data", StringComparison.OrdinalIgnoreCase) == true;
        if (!IsFromApp(context.Request) || (isForm && !context.Request.Headers.ContainsKey("X-Requested-With")))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (!isForm && !context.Request.HasJsonContentType())
        {
            context.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            return;
        }

        context.Response.Headers.CacheControl = "no-store";
        if (await ReadAsync(context, isForm) is not { } arguments)
        {
            await Results.Problem("The arguments are missing or can't be read.", statusCode: StatusCodes.Status400BadRequest).ExecuteAsync(context);
            return;
        }

        var validation = new CallValidation(context.RequestServices);
        for (var i = 0; i < arguments.Length; i++)
        {
            var (name, _, title, _, rules, _, _) = _parameters[i];
            validation.Check(name, title, arguments[i], arguments, rules);
            validation.CheckInside(name, arguments[i]);
        }

        if (validation.Count > 0)
        {
            await Results.ValidationProblem(validation.Result).ExecuteAsync(context);
            return;
        }

        var output = new ArrayBufferWriter<byte>();
        _create ??= ActivatorUtilities.CreateFactory(type, _own);
        var target = _create(context.RequestServices, [.. _own.Select(o => o == typeof(HttpContext) ? (object)context : context.User)]);
        try
        {
            if (await run(target, arguments) is { } write)
            {
                using var json = new Utf8JsonWriter(output, s_write);
                write(json);
            }
        }
        catch (ValidationException e)
        {
            validation.Add(e);
            await Results.ValidationProblem(validation.Result).ExecuteAsync(context);
            return;
        }
        finally
        {
            if (target is IAsyncDisposable later)
            {
                await later.DisposeAsync();
            }
            else
            {
                (target as IDisposable)?.Dispose();
            }
        }

        if (output.WrittenCount == 0)
        {
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        }

        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.ContentLength = output.WrittenCount;
        await context.Response.Body.WriteAsync(output.WrittenMemory, context.RequestAborted);
    }

    /// <summary>
    /// Whether one of the app's own pages has sent it. Otherwise another site could make a visitor's browser call the server as
    /// that visitor. Browsers always tell where a request comes from, so one that doesn't isn't from a browser.
    /// </summary>
    internal static bool IsFromApp(HttpRequest request)
    {
        if (request.Headers["Sec-Fetch-Site"] is [{ } site, ..])
        {
            return site == "same-origin";
        }

        // The scheme can be another one here, behind a proxy.
        return request.Headers.Origin is not [{ } origin, ..]
            || (Uri.TryCreate(origin, UriKind.Absolute, out var from)
                && Uri.TryCreate($"{from.Scheme}://{request.Host.ToUriComponent()}", UriKind.Absolute, out var to)
                && from.Authority == to.Authority);
    }

    /// <summary>The arguments, or null when they aren't what the method takes.</summary>
    private async Task<object?[]?> ReadAsync(HttpContext context, bool isForm)
    {
        try
        {
            var form = isForm ? await context.Request.ReadFormAsync(context.RequestAborted) : null;
            using var body = form is not null
                ? JsonDocument.Parse(form["arguments"].ToString())
                : await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted);
            // Nothing below waits for anything, so it is all on this thread.
            FileConverter.Files = form?.Files;
            var arguments = new object?[_parameters.Length];
            for (var i = 0; i < arguments.Length; i++)
            {
                var parameter = _parameters[i];
                if (parameter.Type == typeof(CancellationToken))
                {
                    arguments[i] = context.RequestAborted;
                    continue;
                }

                if (body.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                if (!body.RootElement.TryGetProperty(parameter.Name, out var value))
                {
                    if (!parameter.IsOptional)
                    {
                        return null;
                    }

                    // The page is from before the method got this parameter.
                    arguments[i] = parameter.Default;
                    continue;
                }

                arguments[i] = value.Deserialize(parameter.Type, s_read);
                if (arguments[i] is null && !parameter.CanBeNull)
                {
                    return null;
                }
            }

            return arguments;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException or IOException and not BadHttpRequestException)
        {
            // The last two are for a form that isn't one, or that ends too early. One that is too large has an answer of its own.
            return null;
        }
        finally
        {
            FileConverter.Files = null;
        }
    }

    /// <summary>A file is its number in the JSON, and comes after it in the form.</summary>
    private sealed class FileConverter : JsonConverter<IFormFile>
    {
        /// <summary>The files in the form that is read now.</summary>
        [ThreadStatic]
        public static IFormFileCollection? Files;

        public override IFormFile Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var number)
                && Files?.GetFile(number.ToString(CultureInfo.InvariantCulture)) is { } file ? file : throw new JsonException();

        public override void Write(Utf8JsonWriter writer, IFormFile value, JsonSerializerOptions options) => throw new NotSupportedException();
    }

    private sealed record Parameter(
        string Name, Type Type, string Title, bool CanBeNull, ValidationAttribute[] Rules, bool IsOptional, object? Default)
    {
        public static Parameter[] Of(MethodInfo method)
        {
            var nullability = new NullabilityInfoContext();
            return [.. method.GetParameters().Select(p => new Parameter(
                p.Name!,
                p.ParameterType,
                p.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? p.Name!,
                nullability.Create(p).WriteState != NullabilityState.NotNull,
                [.. p.GetCustomAttributes<ValidationAttribute>()],
                p.HasDefaultValue,
                p.HasDefaultValue ? DefaultOf(p) : null))];
        }

        private static object? DefaultOf(ParameterInfo parameter)
        {
            var type = Nullable.GetUnderlyingType(parameter.ParameterType);
            return parameter.DefaultValue switch
            {
                // Reflection says null for "default", and a number for an enum that can be null.
                null when parameter.ParameterType.IsValueType && type is null => RuntimeHelpers.GetUninitializedObject(parameter.ParameterType),
                { } value when type is { IsEnum: true } => Enum.ToObject(type, value),
                var value => value,
            };
        }
    }
}

/// <summary>Checks arguments against the attributes in <c>System.ComponentModel.DataAnnotations</c>, also inside objects and lists.</summary>
internal sealed class CallValidation(IServiceProvider services)
{
    /// <summary>What comes from JSON can't be deeper than this.</summary>
    private const int MaxDepth = 64;

    /// <summary>As many as MVC gives. Otherwise a long list where everything is wrong takes much more memory than the list itself.</summary>
    private const int MaxErrors = 200;

    /// <summary>A key in a dictionary comes from the browser, and is in the path of everything inside it.</summary>
    private const int MaxKey = 100;

    private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, List<string>> _errors = [];

    public int Count { get; private set; }

    private bool IsFull => Count >= MaxErrors;

    public Dictionary<string, string[]> Result => _errors.ToDictionary(e => e.Key, e => e.Value.ToArray());

    public void Add(ValidationException error) => Add("", error.ValidationResult);

    /// <summary>Checks a value against its own attributes.</summary>
    /// <param name="path">Where the value is, such as <c>order.Lines[0].Quantity</c>.</param>
    /// <param name="title">What the messages call it.</param>
    /// <param name="value">The value.</param>
    /// <param name="owner">What it is in.</param>
    /// <param name="rules">The attributes.</param>
    public void Check(string path, string title, object? value, object owner, IEnumerable<ValidationAttribute> rules)
    {
        var context = new ValidationContext(owner, title, services, items: null) { MemberName = path.Split('.')[^1] };
        // There is nothing more to say about one that is missing.
        foreach (var rule in rules.OrderByDescending(r => r is RequiredAttribute).TakeWhile(_ => !IsFull))
        {
            if (rule.GetValidationResult(value, context) is { } problem)
            {
                Add(path, problem.ErrorMessage);
                if (rule is RequiredAttribute)
                {
                    return;
                }
            }
        }
    }

    /// <summary>Checks everything in an object or a list.</summary>
    public void CheckInside(string path, object? value, int depth = 0)
    {
        if (IsFull || value is null or string or IFormFile || depth > MaxDepth)
        {
            return;
        }

        if (value is IDictionary map)
        {
            foreach (DictionaryEntry item in map)
            {
                if (IsFull)
                {
                    return;
                }

                var key = $"{item.Key}";
                CheckInside($"{path}[{(key.Length > MaxKey ? $"{key[..MaxKey]}…" : key)}]", item.Value, depth + 1);
            }

            return;
        }

        if (value is IEnumerable items)
        {
            var i = 0;
            foreach (var item in items)
            {
                if (IsFull)
                {
                    return;
                }

                CheckInside($"{path}[{i++}]", item, depth + 1);
            }

            return;
        }

        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || type.Namespace?.Split('.')[0] == "System" || (!type.IsValueType && !_seen.Add(value)))
        {
            return;
        }

        var before = Count;
        var parameters = type.GetConstructors().SelectMany(c => c.GetParameters()).ToLookup(p => (p.Name, p.ParameterType));
        foreach (var property in type.GetProperties().Where(p => p.CanRead && p.GetIndexParameters().Length == 0))
        {
            // A record has its attributes on the parameters of the constructor.
            var parameter = parameters[(property.Name, property.PropertyType)].FirstOrDefault();
            var rules = property.GetCustomAttributes<ValidationAttribute>().Concat(parameter?.GetCustomAttributes<ValidationAttribute>() ?? []).ToList();
            if (rules.Count == 0 && parameter is null && !property.CanWrite)
            {
                // It is worked out from the others.
                continue;
            }

            var inner = property.GetValue(value);
            var display = property.GetCustomAttribute<DisplayAttribute>() ?? parameter?.GetCustomAttribute<DisplayAttribute>();
            Check($"{path}.{property.Name}", display?.GetName() ?? property.Name, inner, value, rules);
            CheckInside($"{path}.{property.Name}", inner, depth + 1);
        }

        // As everywhere in .NET, what is about the whole object can expect that its parts are right.
        var context = new ValidationContext(value, services, items: null);
        if (Count == before)
        {
            foreach (var rule in type.GetCustomAttributes<ValidationAttribute>())
            {
                Add(path, rule.GetValidationResult(value, context));
            }
        }

        if (Count == before && value is IValidatableObject own)
        {
            foreach (var result in own.Validate(context).TakeWhile(_ => !IsFull))
            {
                Add(path, result);
            }
        }
    }

    private void Add(string path, ValidationResult? result)
    {
        foreach (var member in result?.MemberNames.DefaultIfEmpty("") ?? [])
        {
            Add(path == "" || member == "" ? path + member : $"{path}.{member}", result!.ErrorMessage);
        }
    }

    private void Add(string path, string? message)
    {
        if (IsFull)
        {
            return;
        }

        if (!_errors.TryGetValue(path, out var messages))
        {
            _errors[path] = messages = [];
        }

        messages.Add(message ?? "");
        Count++;
    }
}

/// <summary>The endpoints for the methods that the pages call.</summary>
internal sealed class ServerCallEndpoints(DotNetPages pages) : EndpointDataSource, IEndpointConventionBuilder
{
    private readonly List<Action<EndpointBuilder>> _conventions = [];
    private readonly List<Action<EndpointBuilder>> _last = [];

    public override IReadOnlyList<Endpoint> Endpoints => [.. pages.Calls.Select(Build)];

    public override IChangeToken GetChangeToken() => DotNetPages.GetChangeToken();

    public void Add(Action<EndpointBuilder> convention) => _conventions.Add(convention);

    public void Finally(Action<EndpointBuilder> finallyConvention) => _last.Add(finallyConvention);

    /// <summary>
    /// Tells which methods anyone can call, when the code doesn't say that it is meant so. What the app has added to the endpoints isn't
    /// known before it has started.
    /// </summary>
    public static void FindOpen(IServiceProvider services)
    {
        if (services.GetService<IAuthorizationPolicyProvider>()?.GetFallbackPolicyAsync().GetAwaiter().GetResult() is not null)
        {
            return;
        }

        // An endpoint can be in a group, which has more on it.
        var open = services.GetRequiredService<EndpointDataSource>().Endpoints.Select(e => e.Metadata)
            .Where(m => !m.Any(x => x is IAuthorizeData or IAuthorizationRequirementData or AuthorizationPolicy or IAllowAnonymous))
            .Select(m => m.GetMetadata<ServerCall>()?.Name).OfType<string>().Distinct().Order().ToList();
        if (open.Count > 0)
        {
            services.GetRequiredService<ILogger<ServerCall>>().LogWarning(
                "Anyone can call these methods on the server, even without signing in: {Methods}. "
                + "Put [Authorize] on the class or the method, or [AllowAnonymous] on a method that is for everyone.", string.Join(", ", open));
        }
    }

    private Endpoint Build(ServerCall call)
    {
        var pattern = $"{PagesideExtensions.RequestPath}/{call.Address}";
        var builder = new RouteEndpointBuilder(call.AnswerAsync, RoutePatternFactory.Parse(pattern), order: 0)
        {
            DisplayName = $"HTTP: POST {pattern}",
        };
        builder.Metadata.Add(new HttpMethodMetadata([HttpMethods.Post]));
        builder.Metadata.Add(new ExcludeFromDescriptionAttribute());
        builder.Metadata.Add(call);
        foreach (var attribute in call.Attributes)
        {
            builder.Metadata.Add(attribute);
        }

        foreach (var convention in _conventions.Concat(Enumerable.Reverse(_last)))
        {
            convention(builder);
        }

        return builder.Build();
    }
}
