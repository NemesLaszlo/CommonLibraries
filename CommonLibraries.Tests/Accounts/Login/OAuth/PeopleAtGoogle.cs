namespace CommonLibraries.Tests.Accounts.Login.OAuth;

/// <summary>Google for many people at once: each has a <see cref="StandInProvider"/> of their own, which the code of the login names.</summary>
internal sealed class PeopleAtGoogle : HttpMessageHandler
{
    private readonly List<StandInProvider> _people = [];

    public StandInProvider Add(string subject, string? email, string? name)
    {
        var person = new StandInProvider { Issuer = PeopleTestApp.Issuer };
        person.Token["sub"] = subject;
        if (email != null)
        {
            person.Token["email"] = email;
            person.Token["email_verified"] = true;
        }
        if (name != null)
            person.Token["name"] = name;
        lock (_people)
        {
            // One provider shows one key.
            if (_people.Count > 0)
                person.ShareKeyOf(_people[0]);
            person.Code = $"{StandInProvider.UsualCode}-{_people.Count}";
            _people.Add(person);
        }
        return person;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        StandInProvider person;
        lock (_people)
            person = _people.FirstOrDefault(p => body.Contains($"code={p.Code}&", StringComparison.Ordinal)
                || body.EndsWith($"code={p.Code}", StringComparison.Ordinal)) ?? _people[0];
        return await person.AnswerAsync(request, cancellationToken);
    }
}
