# Sign-in

How people get into the application. The library has six logins. An installation chooses in its settings which of them are on,
and several can be on at once.

| Login | What a person does | Who checks the password |
|---|---|---|
| Password | Types a name and a password that they chose here | The application |
| Company directory | Types the name and password that they have at work | The directory of the company |
| Windows | Clicks once. The browser sends the account with which they are signed in to the computer | The domain of the company |
| Microsoft, Google, Okta | Goes to the page of the provider, signs in there, and comes back | The provider |

The words of this guide:

- An **account** is the row in the database of the application that stands for a person. Every login ends at one.
- A **session** means that somebody is signed in on one device. The browser keeps a cookie with a random secret, the database
  knows whose it is. The end of the session in the database signs the person out.
- A **company directory** is a server with the names, passwords and groups of all people of a company. Active Directory from
  Microsoft is the best known one. **LDAP** is the language in which programs ask such a server.
- A **domain** is a network of Windows computers with one Active Directory.
- A **provider** is another service that says who somebody is. The application never sees the password.
- A **tenant** is the part of Microsoft Entra ID that belongs to one company.
- A [**permission**](permissions.md) says what somebody may do. `SuperAdmin` includes all others.

## Which one to switch on

![Everybody: Password, or Microsoft and Google. The people of a company: the login of the place where their accounts are, or Password without registration](diagrams/sign-in-choice.png)

- Start with the place where the accounts are today. Nobody wants one more password, and somebody who leaves the company loses
  the access here too.
- Microsoft, Google and Okta let only people in who have linked the login to an account that exists already. For everybody else, set
  `AllowNewUsers` to true. With Google that is everybody in the world, unless its audience is Internal.
- Directory, Windows and Okta make sense inside a company only. An application has to say that it supports them, see
  below. In all others, the start stops when one of them is on.

## Add it to the application

```csharp
builder.Services.Common().AddAccounts<ErrorCode, AppDb, Permission>(builder.Configuration, "BookStore", MapError,
    PermissionTree.Includes, accounts =>
{
    accounts.AllowCompanyLogins();      // only when the settings may switch on Directory, Windows and Okta
    accounts.SendMailWith<AppMail>();   // only when the application sends emails: links to confirm an address and to a new password
});

var app = builder.Build();
// after the migration, before the first request
await app.Services.InitializeAccountsAsync();

app.Common().UseAccounts();             // the first one
app.Common().UseSecurityHeaders();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
```

`AppDb` implements `IAccountsDbContext`, and a migration adds its tables. `MapError` gives each `AccountError` a code of your
application. `Permission` and `PermissionTree` are explained in [Permissions](permissions.md). `AddAccounts` also needs
`AddBaseServices` and `AddMvcFilters`, see [Getting started](getting-started.md).

Then copy the sections `HttpSettings` and `LoginSettings` from the
[sample](../CommonLibraries.Accounts/appsettings.sample.json). It explains every setting. A change needs a restart, except for
`Local:AllowRegistration` and `CleanUp`.

## The first administrator

Somebody has to be the first one. Who that is depends on the logins:

| Switched on | The first administrator |
|---|---|
| Password | Whoever sends the setup form. `/login` shows it while `setupOpen` is true. Until then nobody can register |
| Directory or Windows | Somebody named in `AdminUsers`, or in a group for `SuperAdmin` in `PermissionGroups`. With a password login besides, either way works |
| Microsoft, Google or Okta, without a password login | The first person who signs in there, also when `AllowNewUsers` is false. When the settings name somebody of the directory, only that person can be the first |

**Do this yourself, right after the installation.** With the setup form or a provider, whoever comes first gets everything.

## Password

It is on by default. People register with a user name, an email address and a password.

- `Local:AllowRegistration` set to false closes the registration.
- `Local:RequireConfirmedEmail` set to true asks people to open a link in an email before the first sign-in. That needs
  `SendMailWith` and `HttpSettings:PublicUrl`, because the links are made from this address.
- Somebody who forgot the password gets a link by email. In an application without emails, an administrator makes the link on the
  [page of the users](permissions.md#give-and-take-them) and hands it over.

## Company directory

The person types the name and password from work. The application asks the directory whether they are right, and stores no
password.

1. Ask the administrators of the directory for a **service account**: an account for the application, with which it looks people up.
   It has to read the directory, nothing else.
2. Set the address and this account. The example is for Active Directory:

   ```json
   "LoginSettings": {
     "Directory": {
       "Enabled": true,
       "Type": "ActiveDirectory",
       "Host": "dc1.example.com",
       "LdapRoot": "OU=Staff,DC=example,DC=com",
       "User": "CN=reader,OU=Services,DC=example,DC=com",
       "AdminUsers": [ "ada" ],
       "PermissionGroups": { "AuditReader": [ "CN=Auditors,OU=Groups,DC=example,DC=com" ] }
     }
   }
   ```

   `LdapRoot` is the place in the directory below which the people are. Whoever is somewhere else cannot sign in. The password
   goes into the environment variable `LoginSettings__Directory__Password`.
3. Start the application. The start stops with a sentence when the service account cannot sign in, or when `LdapRoot` or a group does
   not exist. When the directory does not answer, the start goes on and the log warns.

Everybody below `LdapRoot` can sign in, and gets an account at the first time:

![At the first sign-in a person gets an account. At every sign-in and every 15 minutes, the login name and the groups give permissions, the email address is taken over, and somebody who is gone loses all sessions](diagrams/sign-in-directory.png)

- The person is known by an id that never changes. Somebody who marries and gets a new login name keeps the account.
- When the user name is taken here, the account gets another one, such as `ada-2`. The person still signs in with the name from
  work.
- Somebody who leaves a group loses the permission, except when they are the last administrator. What an administrator gave on the page
  of the users stays.
- The email address comes from the directory and counts as confirmed, because the company administers it. The person cannot change it here.
  When another account has confirmed the same address before, this one has none, and the log says which account it is.
- Nobody gets a link to a new password here. The page for a forgotten password gives everybody the same answer, so write next to it that
  people with a password from work change it there.
- Remove the name of somebody who leaves from `AdminUsers`. Whoever gets this login name next would be an administrator.

## Windows

Somebody who is signed in to a computer of the domain clicks a button, and is in. The browser proves who it is with the method
`Negotiate`: Kerberos, or the older NTLM. The rest is the company directory, so set up `LoginSettings:Directory` first, for Active
Directory. `Directory:Enabled` can stay false when people should not type a password.

1. Set the domain:

   ```json
   "Windows": { "Enabled": true, "Domain": "example.com" }
   ```

2. Prepare the server. `app.example.com` is the name in the address of the application, and `EXAMPLE` the short name of the domain:

   | Server | What to do |
   |---|---|
   | IIS | Install "Windows Authentication" of the web server role. Set both Windows Authentication and Anonymous Authentication to Enabled for the application. The second one is for all other pages |
   | Windows without IIS | As an administrator of the domain, give the name to the user that runs the application: `setspn -S HTTP/app.example.com EXAMPLE\app-service` |
   | Linux | Install the Kerberos library: `libgssapi-krb5-2` on Debian and Ubuntu, `krb5-libs` on Alpine and Red Hat. Give the name to an account of the domain as above. Make a keytab file with [ktpass](https://learn.microsoft.com/aspnet/core/security/authentication/windowsauth#linux-and-macos-environment-configuration), and set `KRB5_KTNAME` to its path. This file is as secret as a password |

3. Tell the browsers that they may send the account to this address. For Edge and Chrome, add it to the zone "Local intranet" of
   Windows; for Firefox, to `network.negotiate-auth.trusted-uris`. Without that they ask for a password, or do nothing.

Two things to know before you switch it on:

- **A proxy in front of the application can mix people up.** The browser proves the account once for a connection. When a proxy
  sends the requests of several people through one connection, one gets the login of another. So this login is refused behind a
  proxy, until `ProxyKeepsConnections` says that each person has a connection of their own.
- **The limits for wrong passwords do not count here.** Whoever types a password into the window of the browser asks the domain, not the
  application. So allow Kerberos only: set the Windows policy "Network security: Restrict NTLM: Incoming NTLM traffic" of the server to
  "Deny all accounts". Its audit policy shows first what else would stop working. On Linux only Kerberos works.

On Linux, the server learns only the name of the person, and not the id. Whoever may change names in Active Directory could sign in as
somebody else there.

## Microsoft, Google and Okta

The person goes to the page of the provider and comes back with a code. The application exchanges it for a proof of who it is.
Nobody can use the code without the client secret, which only the application and the provider know:

![The browser goes to the provider and comes back with a code. The application exchanges the code and its secret for a signed token, finds the account and sends a session cookie](diagrams/sign-in-provider.png)

All three need the same things:

1. Set `HttpSettings:PublicUrl` to the address that people type, such as `https://app.example.com`.
2. **Register the application** at the provider, with the steps below. The provider wants the **redirect URI**: the address to which the
   browser comes back. It is the public address with `/api/account/callback/` and the name of the provider, letter for letter. Upper
   case counts.
3. The provider shows a **client ID**, which is public, and a **client secret**, which is a password of the application. They are
   `AppId` and `AppSecret` in the settings.
4. Restart, and sign in.

Only `http://localhost` works without HTTPS, so that a developer can try it. Providers move their menus around. When a name is not where
these steps say, search for the word in quotes.

### Microsoft

In the [Microsoft Entra admin center](https://entra.microsoft.com), with at least the role "Application Developer":

1. Open "Entra ID", "App registrations", and select "New registration". People see the name when they sign in.
2. Under "Supported account types", choose who can sign in. `TenantId` has to fit:

   | Supported account types | `TenantId` | Who |
   |---|---|---|
   | Single tenant only | The "Directory (tenant) ID" | The people and guests of your company |
   | Multiple Entra ID tenants | `organizations` | Everybody with an account of any company |
   | Any Entra ID Tenant + Personal Microsoft accounts | `common` | These, and private accounts |

3. Select "Register". The page "Overview" shows the "Application (client) ID" for `AppId`, and the "Directory (tenant) ID".
4. Open "Authentication", select "Add Redirect URI", and take the tile "Web", not "Single-page application". Enter
   `https://app.example.com/api/account/callback/microsoft`.
5. Open "Certificates & secrets", "Client secrets", and select "New client secret". Copy the "Value" now, because it is
   never shown again. The "Secret ID" is something else.

```json
"Microsoft": { "Enabled": true, "AppId": "...", "TenantId": "...", "AllowNewUsers": true }
```

The secret goes into `LoginSettings__OAuthSettings__Microsoft__AppSecret`.

- **The secret expires**, after 24 months at the latest, and then nobody can sign in this way. Write the date into a calendar. Make a
  new secret before that day, set it and restart.
- Microsoft advises against secrets in production and recommends certificates. The library can only use a secret. So keep its time
  short, Microsoft says less than 12 months, and let nobody but the application read it.
- To let only some people of your company in, open "Entra ID", "Enterprise apps", the application, "Properties", and set
  "Assignment required?" to Yes. Then add them under "Users and groups".
- In some companies people may not accept a new application themselves. There an administrator selects "Grant admin consent" under
  "API permissions" of the app registration.

### Google

In the [Google Cloud console](https://console.cloud.google.com):

1. Choose a project at the top, or create one.
2. Open "Google Auth Platform" and select "Get started". It asks for the name that people see, an email address for their questions, and the
   "Audience". Internal is for the people of your own Google Workspace. External is for everybody with an account of Google.
   Do not take Personal: it lets only yourself in, for good.
3. With External, open "Audience" and select "Publish app", or it stays in the state "Testing".
4. Open "Clients", select "Create client", and choose "Web application". Under "Authorized redirect URIs", not "JavaScript origins", enter
   `https://app.example.com/api/account/callback/google`.
5. Select "Create", and copy the "Client ID" and the "Client secret" now. The secret is never shown again.

```json
"Google": { "Enabled": true, "AppId": "...", "AllowNewUsers": true }
```

The secret goes into `LoginSettings__OAuthSettings__Google__AppSecret`.

- A new or changed address can take from five minutes to a few hours until it works.
- The address needs a real domain such as `example.com`. Google takes no IP addresses and no names that exist only in your network.
- Google deletes a client that nobody used for six months. It sends an email 30 days before.

### Okta

In the Okta Admin Console, signed in as an administrator:

1. Open "Applications", in newer consoles below "Applications and Resources", and select "Create App Integration". If it asks, take the
   "Classic experience".
2. The "Sign-in method" is "OIDC - OpenID Connect", and the application is a "Web Application".
3. "Authorization Code" is enough as the grant type. Leave the box about DPoP empty.
4. Under "Sign-in redirect URIs", enter `https://app.example.com/api/account/callback/okta`. The sign-out addresses can be empty.
5. Under "Assignments", choose who may sign in: everybody in your organization, or some groups. Others get an error.
6. Select "Save". The tab "General" shows the "Client ID" and the secret, under "Client Credentials".

```json
"Okta": { "Enabled": true, "AppId": "...", "OktaDomain": "https://example.okta.com", "AllowNewUsers": true }
```

The secret goes into `LoginSettings__OAuthSettings__Okta__AppSecret`. The menu under your name at the top right shows the
domain.

- People are known by this address and their id. After a change of `OktaDomain` or `IssuerUrl`, everybody is a stranger and gets a
  new account.
- `IssuerUrl` is only for companies with an authorization server of their own. It is the "Issuer URI" under "Security",
  "API", "Authorization Servers". Such a server needs an access policy that lets this application in.

## Several logins for one account

Somebody with an account can add a login of Microsoft, Google or Okta to it. From then on both ways lead to the same account. The
library never does this by itself because two email addresses are the same: an address can belong to somebody else by now.

- The person needs the password of the account. An account without one, for example from the directory, needs a sign-in in the last five
  minutes.
- An account has at most one login of each provider, and a login belongs to one account.
- The last way to sign in cannot be removed.
- People from the directory stay under its control: when they are disabled there, the linked login does not let them in either.

## What you build

The library has the endpoints, your application has the pages. These addresses are fixed, because links and providers lead to them:

| Page | What it does |
|---|---|
| `/login` | Shows the logins that are on. Shows what went wrong, from `provider` and `error` in its address |
| `/confirm-email` | Sends `token` from its address to `POST api/account/email/confirm`. Only with emails |
| `/reset-password` | Asks for a new password and sends it with `token` to `POST api/account/password/reset`. Also without emails, for the links of administrators |

### The sign-in page

`GET api/account/methods` says what to show:

```json
{ "local": true, "directory": false, "windows": false, "providers": [ "google" ], "registrationOpen": true, "passwordResetByMail": true, "setupOpen": false }
```

| Field | Show |
|---|---|
| `setupOpen` | The form for the first administrator, in place of the one for `local`: `POST api/account/setup` with `userName`, `password` and perhaps `email` |
| `local` | A form with name and password: `POST api/account/login` |
| `directory` | A form with name and password: `POST api/account/login/directory`. When both are on, say which password you want |
| `windows` | A link to `/api/account/login/windows?returnUrl=/orders` |
| `providers` | For each one a link to `/api/account/login/google?returnUrl=/orders` |
| `registrationOpen` | A link to your registration, which sends `POST api/account/register` |
| `passwordResetByMail` | A link to a page that sends `userNameOrEmail` to `POST api/account/password/forgot` |

- Windows and the providers need a real link and not a request from a script, because the browser has to go there.
- `returnUrl` is the page to show afterwards. It has to begin with `/` and have at most 1000 characters. Anything else leads to the
  start page, so nobody can send people from your sign-in to another site.
- The forms get the signed-in user as the answer, the same as `GET api/account/me`. A registration gets 202 without a user
  when the address has to be confirmed first: say that an email is on its way.
- When the user's `profileComplete` is false, ask for the fields of your application next. People from a directory or a provider have not
  seen your registration.
- When the application is not at the root of its host, `PublicUrl` has the path too: with `https://example.com/shop`, the page is
  `/shop/login`, and the address for Google `https://example.com/shop/api/account/callback/google`. Your links and
  requests begin with `/shop/api/account/`, but `returnUrl` is without `/shop`.

### Texts for a failed login at a provider or with Windows

The browser comes back to `/login?provider=google&error=canceled&returnUrl=%2Forders`. `returnUrl` is there when the person wanted to go
somewhere; give it to the next attempt. An error of a link that began on your profile page comes back to that page.

Put the name of the provider in place of Google.

| `error` | What to say | Who can help |
|---|---|---|
| `canceled` | You were not signed in. Try again. If Google does not let you in, ask your administrator. | The person |
| `expired` | That took too long. Try again. | The person |
| `unavailable` | Google does not answer now. Try again later, or sign in another way. | Nobody, or the administrator |
| `refused` | Google does not accept this application now. Tell an administrator. | The administrator: mostly the secret has expired |
| `failed` | The sign-in did not work. Tell an administrator. | The administrator: the log has the reason |
| `notEnabled` | You cannot sign in with Google here. | The person |
| `newUsersNotAllowed` | There is no account for you here yet. Sign in another way first, then add Google in your profile. | The person |
| `setupNotDone` | This application is not set up yet. | The administrator, see [The first administrator](#the-first-administrator) |
| `accountDisabled` | Your account is disabled. Ask your administrator. | The administrator |
| `emailTaken` | You are signed in with a new account. It has no email address, because another account has yours. If that one is yours too, sign in there and add Google in your profile. | The person |
| `linkedToAnotherAccount` | This login belongs to another account here. | The person |
| `alreadyLinked` | Your account has a login of Google already. Remove it first. | The person |
| `unknownWindowsAccount` | This Windows account cannot sign in here. | The administrator: another domain, or not below `LdapRoot` |

- With `emailTaken` the person **is** signed in. Show the text and a button to go on, not the forms.
- Everybody can write such an address by hand. Show only your own texts for these values, and never the value itself.

### Texts for the forms

The answer has the code that your `MapError` gives. These can come on the pages around the sign-in:

| `AccountError` | Status | Comes when | What to say |
|---|---|---|---|
| `WrongPassword` | 400 | The name or the password is wrong, or the person has to wait | The name or password is not right. After several attempts, wait 15 minutes. |
| `EmailNotConfirmed` | 403 | The password is right, the address is not confirmed yet | Open the link in our email first. With a button for `POST api/account/email/resend` |
| `NotAllowed` | 403 | The account is disabled, this login is off, or the setup is not done | You cannot sign in with this account. |
| `DirectoryUnavailable` | 503 | The directory does not answer | The directory of the company does not answer. Try again later. |
| `TooManyRequests` | 429 | Too many registrations or emails from here | Too many attempts. Try again in 15 minutes. |
| `UserNameTaken` | 409 | A registration with a name that somebody has | This user name is taken. |
| `EmailTaken` | 409 | The link in an email, when another account has confirmed the address | This email address belongs to another account. |
| `InvalidToken` | 400 | A link was used before or is too old | This link does not work any more. Ask for a new one. |
| `InvalidInput` | 400 | A field does not fit | What the field needs |
| `SignInAgain` | 403 | Adding a login, without a password and signed in more than five minutes ago | Sign in again, then add the login. |
| `ProfileIncomplete` | 403 | Fields of your application are missing | Lead to the page that asks for them |
| `NotSignedIn` | 401 | There is no session, or it has ended | Lead to `/login` |

`WrongPassword` does not say whether the name exists, or whether the person has to wait. Otherwise strangers could find out who has an
account. The time does not tell it either: each of these answers takes a second. Only a directory that needs longer than that can still
be slower for a name that it has.

### Linked logins on the profile page

| Request | What it does |
|---|---|
| `GET api/account/logins` | The linked ones: `[ { "provider": "google" } ]` |
| `POST api/account/logins/google` | Begins to link one, with `{ "password": "...", "returnUrl": "/profile" }`. The answer has a `url`, which the page opens next: `location.href = answer.url` |
| `DELETE api/account/logins/google` | Removes it. `NotAllowed` when it is the last way to sign in |

When it did not work, the browser comes back to `returnUrl` with `provider` and `error` from the table above.

## In detail

### Settings

All are below `LoginSettings`, except those that begin with `HttpSettings`. The
[sample](../CommonLibraries.Accounts/appsettings.sample.json) has the rest, with examples.

| Setting | Default | Meaning |
|---|---|---|
| `HttpSettings:PublicUrl` | empty | The address for browsers. Without it, the address of each request counts. Has to begin with `https://` when a provider is on |
| `HttpSettings:TrustedProxies` | empty | The proxies in front of the application. Without them, all visitors behind a proxy count as one for the limits |
| `SessionDuration` | 14 days | How long somebody stays signed in without using the application |
| `SessionCheckInterval` | 30 seconds | How long a server may take to notice a sign-out on another one |
| `Local:Enabled`, `Local:AllowRegistration` | true | The password login, and who makes accounts |
| `Local:RequireConfirmedEmail` | false | Whether the address has to be confirmed first. Administrators do not need it |
| `Directory:Port` | 636, or 389 | 636 with `Ldaps`, otherwise 389 |
| `Directory:Encryption` | `Ldaps` | Or `StartTls`. `None` sends the passwords without encryption |
| `Directory:Timeout` | 10 seconds | How long a login waits for the directory |
| `Directory:RecheckInterval` | 15 minutes | How often the directory is asked about somebody who is signed in |
| `Directory:OfflineLimit` | 8 hours | How long people stay signed in while the directory does not answer |
| `Windows:Domain` | none | Required with this login. Users of other domains are refused |
| `Windows:ProxyKeepsConnections` | false | Allows this login behind a proxy |
| `OAuthSettings:SessionDuration` | 12 hours | How long a login at a provider lasts, also for somebody who works all the time |
| `OAuthSettings:<Provider>:AllowNewUsers` | false | Whether strangers get an account |

Settings that are missing or contradict each other stop the start. The message names every one of them. A secret is never in it.

### Limits

Counted for 15 minutes (`Limits:Window`). An address is one client; with IPv6, its /48 network is.

| Setting | Default | What is counted |
|---|---|---|
| `Limits:LocalMaxFailures` | 5 | Wrong passwords for one name from one client |
| `Limits:DirectoryMaxFailures` | 3 | The same for the directory |
| `Limits:DirectoryMaxFailuresFromAllClients` | 4 | For one name of the directory, from everywhere. Keep it below the limit of the directory, which would lock the person out of everything at work |
| `Limits:MaxFailuresPerClient` | 100 | Wrong passwords from one client, for all names |
| `Limits:MaxRequestsPerClient` | 20 | Registrations and requests for emails from one client |

Providers and the domain have limits of their own.

### Passwords and links

- A password has 10 to 200 characters. A user name has 3 to 40 letters, digits, dots, underscores and hyphens.
- A link to a new password works once, for one hour. A link that confirms an address works for three days.
- A link that an administrator handed over ends when the account gets a permission. Otherwise whoever made it could use the permission.
- A new password ends all other sessions.
- When the link to a new password is the first proof that the mailbox belongs to the person, it also removes the linked logins. Somebody
  else could have registered with this address before and linked their own.
- An address belongs to the first account that confirms it. Several accounts can have the same one before that.

### What each login knows about a person

| Login | The person is known by | Email address counts as confirmed |
|---|---|---|
| Password | The user name | After the link in the email |
| Active Directory | `objectGUID` | Yes, the company administers it |
| OpenLDAP | `entryUUID` | Yes, for the same reason |
| Windows | The same `objectGUID`. Windows servers look it up with the security identifier, Linux servers with the name in the Kerberos ticket | Yes, it comes from the directory |
| Microsoft | `tid` and `oid` | No. The administrator of any tenant can write any address there |
| Google | `sub` | For `@gmail.com` and Google Workspace |
| Okta | The issuer and `sub` | When Okta says so |

- An address of the directory is taken over at every sign-in and at every check of somebody who is signed in. Accounts that have it and
  never confirmed it lose it. So a stranger can register with the address of a colleague, but not keep it.
- When another account has confirmed it, the person signs in without an address, and the two accounts are not joined. The next check tries
  again, so the address comes as soon as the other account has another one or is deleted. Of two people with one address in the
  directory, the first one keeps it.
- When the directory has no address for somebody any more, or not the person, the account loses it as well. The company may give it to
  somebody else, who would get the emails. Somebody who is only disabled keeps it. An address that is not valid changes nothing.
- **Only the company should be able to write the addresses in the directory.** Where people can change their own one, they could take that
  of somebody else here.
- The application asks providers for `openid`, `profile` and `email` and nothing else. It keeps no token of theirs.
- A login at a provider has to end within 15 minutes, in the browser in which it began.
- Signing out ends the session here. The person stays signed in at the provider.
- A provider does not tell when somebody has left the company. So a session from there lasts for 12 hours and not for 14 days. Disable the
  account here when it has to end at once.

### Finding out what is wrong

| What you see | Look at |
|---|---|
| A page of the provider about a "redirect URI", `AADSTS50011` or `redirect_uri_mismatch` | The address registered there. It has to be the same as `PublicUrl` with `/api/account/callback/<provider>` |
| `refused` for everybody, after it worked for months | The secret at Microsoft has expired |
| `expired` for everybody | `PublicUrl` is not the address that browsers show, so the cookie of the login does not come back |
| `failed`, and the log says that the token is too old or from the future | The clock of the server |
| `newUsersNotAllowed` for everybody | `AllowNewUsers` is false, and nobody has linked the login |
| The start stops with "does not support LoginSettings:..." | The application does not call `AllowCompanyLogins()` |
| The certificate of the directory is not accepted | `Host` has to be a name in the certificate. For a private authority, set `CaCertificatesPath`. The variable `LDAPTLS_REQCERT` and `ldap.conf` do not switch the check off here |
| Windows asks for a password | The browser does not trust the address yet, or the name of the application has no `setspn` entry |

- For each failed login at a provider or with Windows, the log has a line with the reason. It never has a password, a code
  or a token.
- For an audit, register an `IAccountEvents` with `AddScoped`. It hears of new accounts, changed permissions, linked logins and names that
  are blocked after wrong passwords.
- `IDirectoryStatus` says when this server last asked the directory, and whether it answered. A status page can show it.

## What was never tried

The tests of the library use servers in containers, and stand-ins for what does not run in one. Nobody has tried the logins with the
services themselves. Sign in with a few people before you rely on a login, also with one who may not come in.

| Login | Tried with | Never tried |
|---|---|---|
| Password | All of it, on SQLite, PostgreSQL, MySQL and SQL Server | A mail server: your application sends the emails |
| Company directory | OpenLDAP, and Samba as a domain controller | A domain controller of Microsoft |
| Windows | A server on Windows without IIS and without a domain, and a stand-in for everything else | Kerberos, a real domain, IIS, HTTP.sys, Linux with a keytab, closing the window for the password |
| Microsoft, Google, Okta | An OpenID Connect server in a container, and a stand-in that answers as each of the three describes it | Microsoft, Google and Okta themselves. The steps in their consoles are from their documentation |
