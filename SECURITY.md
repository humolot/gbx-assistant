# Security

## Reporting a vulnerability

Please do not open a public issue for security problems. Email the maintainers through the contact on https://gbxstudios.com with the details and steps to reproduce.

## How GBX Assistant handles your data

- The Anthropic API key is encrypted with Windows DPAPI for the current user and sent only to `api.anthropic.com`.
- Screenshots are sent to the Anthropic API only while a task runs and are not written to disk.
- Voice audio is processed locally and never uploaded.
- The app uses no keyboard hooks. Global shortcuts use `RegisterHotKey`.
- Consequential actions (sending, deleting, paying, installing, changing settings) require approval.
