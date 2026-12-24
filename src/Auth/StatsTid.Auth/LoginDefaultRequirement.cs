using Microsoft.AspNetCore.Authorization;

namespace StatsTid.Auth;

/// <summary>
/// The fallback rule for a route that names none (SEC-081): closed unless opened. A route is opened
/// with <c>AllowAnonymous()</c>; <see cref="LoginDefaultHandler"/> decides the rest.
/// </summary>
public sealed class LoginDefaultRequirement : IAuthorizationRequirement;
