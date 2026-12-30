# Security Policy

## Supported versions

Security fixes are applied to the latest code on the `main` branch.

| Version | Supported |
|---|---|
| `main` (latest) | ✅ |
| Older releases | ❌ |

## Reporting a vulnerability

Please **do not** report security vulnerabilities through public GitHub issues, discussions or pull requests.

Instead, report them privately using either of these channels:

1. **GitHub private vulnerability reporting** — on the repository page, go to **Security → Report a vulnerability**
   (GitHub Security Advisories). This is the preferred channel.
2. **Email** — <cesariosingeve@gmail.com> with the subject `Folio security`.

Please include, as far as you can:

- a description of the vulnerability and its impact;
- steps to reproduce (a proof of concept, sample `.folio` archive or journal folder if relevant);
- the Folio version/commit and Windows version you tested on;
- any suggested fix or mitigation.

You can expect an acknowledgement within a few days. Please give the project a reasonable amount of time to
investigate and release a fix before disclosing the issue publicly.

## Scope

Folio is a local desktop application. It has no server component, no telemetry and makes no network requests as
part of normal use. Areas of particular interest include:

- parsing of untrusted files: `.folio` archives, journal folders, `page.json`, `ink.bin`, imports of images and
  custom templates;
- the PDF, PNG and PPTX exporters;
- handling of malformed or oversized inputs (zip bombs, huge images, path traversal inside `.folio` archives).

Social engineering, denial-of-service against your own machine and issues in third-party dependencies of the .NET
runtime are generally out of scope.

## Safe harbour

The project will not pursue legal action against researchers who act in good faith, avoid privacy violations and
data destruction, and give the maintainer reasonable time to fix the issue before public disclosure.

Thank you for helping keep Folio and its users safe.
