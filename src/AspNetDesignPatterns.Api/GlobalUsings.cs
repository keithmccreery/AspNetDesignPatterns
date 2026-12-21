// Project-wide usings, in addition to those enabled by <ImplicitUsings>.
// The Result / Error vocabulary is used by nearly every service and handler.
// KAM.Common's DI contracts, one namespace per folder: every slice implements some of these
// (endpoints, handlers, settings, dependency modules).
global using KAM.Common.DependencyInjection.Dependencies;
global using KAM.Common.DependencyInjection.Endpoints;
global using KAM.Common.DependencyInjection.RequestHandlers;
global using KAM.Common.DependencyInjection.Settings;
global using KAM.Common.Results;
