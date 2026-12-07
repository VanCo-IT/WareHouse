namespace CommercialWms.Api.Contracts.Auth;

public sealed record DemoLoginAccountResponse(
    string Label,
    string UserName,
    string Password);
