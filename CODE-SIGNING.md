# Code signing policy

**Status: releases are not signed yet.** This page says how they will be, and what is needed for it.

- Only files built by the `release` workflow from this repository are signed: `Ledge.exe`, `Ledge.dll`, `Ledge.Core.dll`, the uninstaller and
  `LedgeSetup.exe`. Files of others, such as .NET, keep the signatures of their makers.
- Author, reviewer and approver: Rezwanur Rahman. Accounts that can release use multi-factor authentication.
- What Ledge sends over the network is in the [privacy policy](PRIVACY.md).

## Turning signing on

The workflow signs as soon as one of these is set up under *Settings > Secrets and variables > Actions*. Nothing in the source has to change.

### Azure Artifact Signing

For organisations and registered businesses in the EU, among others; for private persons only in the USA and Canada. Needs a paid Azure subscription.
Create an Artifact Signing account, pass the identity validation, and add a *Public Trust* certificate profile. Create an app registration with a federated
credential for the environment `release` of this repository, and give it the role *Artifact Signing Certificate Profile Signer*.

| Kind | Name | Example |
| --- | --- | --- |
| variable | `AZURE_SIGNING_ENDPOINT` | `https://weu.codesigning.azure.net/` |
| variable | `AZURE_SIGNING_ACCOUNT` | name of the account |
| variable | `AZURE_SIGNING_PROFILE` | name of the certificate profile |
| secret | `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID` | of the app registration |

### SignPath Foundation

Free for open source projects that are accepted, after a first unsigned release. The publisher that Windows shows is *SignPath Foundation*. Apply at
[signpath.org](https://signpath.org/), then create the artifact configurations `program` and `installer` there. Once it is active, this page has to say:
"Free code signing provided by SignPath.io, certificate by SignPath Foundation."

| Kind | Name |
| --- | --- |
| variable | `SIGNPATH_ORGANIZATION_ID`, `SIGNPATH_PROJECT`, `SIGNPATH_POLICY` |
| secret | `SIGNPATH_API_TOKEN` |

## What signing does and does not do

It shows who made a file and that nobody changed it. Smart App Control needs it. A new signed program can still get the SmartScreen notice "Windows
protected your PC" until enough people have installed it; that is decided by Microsoft and cannot be switched off by a developer.
