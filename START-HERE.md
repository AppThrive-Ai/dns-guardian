# START HERE - DNS Guardian

This file is for the project owner. Follow it after extracting this folder.

## Goal

Your job is deliberately small: create the Git repository, connect it to GitHub, give Copilot the repository, and let the engineering workflow run until an installable test build exists or an explicit escalation condition is reached.

Do not start implementation by hand unless you intentionally want to take over development.

## 1. Put the folder on the Windows development PC

Extract the project to a short, normal development path, for example:

`C:\src\dns-guardian`

The repository should contain `PRD.md`, `AGENTS.md`, `AUTONOMOUS-DEVELOPMENT.md`, this file, `.github`, and `docs` before code generation begins.

## 2. Read only these documents yourself

You do not need to read every engineering document before starting. Read:

1. `PRD.md` - product requirements and scope.
2. `docs/product-decisions.md` - compact list of decisions already made.
3. `AUTONOMOUS-DEVELOPMENT.md` - rules for autonomous implementation and escalation.

The coding agents are instructed to read the remaining documents.

## 3. Create the local Git repository

The commands below assume the extracted project folder is:

`C:\src\dns-guardian`

Open **Windows Terminal / PowerShell** and run these commands exactly, one at a time:

    cd C:\src\dns-guardian
    git --version
    git status

If `git status` says this is not a Git repository, continue with:

    git init -b main
    git add .
    git status
    git commit -m "docs: initialize DNS Guardian product specification"

If Git stops because your identity is not configured, run the following two commands using your real name and the email address associated with your GitHub account:

    git config --global user.name "Bogdan"
    git config --global user.email "YOUR_GITHUB_EMAIL"

Then run:

    git add .
    git commit -m "docs: initialize DNS Guardian product specification"

Confirm the first commit exists:

    git log -1 --oneline

Expected result: one initial commit containing the project specification and agent/bootstrap documentation.

Do not put passwords, access tokens, signing certificates, `.pfx` files, private keys, or other secrets in the repository.

## 4. Create and push the GitHub repository

Recommended repository name:

`dns-guardian`

Keep it private during autonomous development. Public release can wait until licensing and release-hardening decisions are complete.

### Recommended path: GitHub CLI

First confirm GitHub CLI is available:

    gh --version

If it is installed, authenticate:

    gh auth login

Follow GitHub CLI's authentication prompts. After authentication succeeds, confirm the account:

    gh auth status

Then, while still in `C:\src\dns-guardian`, create the private GitHub repository, configure it as `origin`, and push `main`:

    gh repo create dns-guardian --private --source=. --remote=origin --push

Verify everything:

    git remote -v
    git branch --show-current
    git status
    git log -1 --oneline

The current branch should be `main`, `origin` should point to the new GitHub repository, and the working tree should be clean.

### If you create the repository on github.com instead

On GitHub, create a new **empty private repository** named `dns-guardian`.

Do **not** ask GitHub to add a README, `.gitignore`, or license because this project already contains its bootstrap files and licensing is intentionally undecided.

After GitHub creates the empty repository, copy the HTTPS repository URL shown by GitHub. It will look like:

`https://github.com/YOUR_GITHUB_USERNAME/dns-guardian.git`

Then run:

    cd C:\src\dns-guardian
    git remote add origin https://github.com/YOUR_GITHUB_USERNAME/dns-guardian.git
    git push -u origin main

Replace `YOUR_GITHUB_USERNAME` with the actual account/organization that owns the repository before running those two commands.

Verify the connection:

    git remote -v
    git status

### If Git says `origin` already exists

Do not add another remote. Inspect the existing one:

    git remote -v

If it is the correct repository, continue with:

    git push -u origin main

If it is wrong, replace it with the correct URL:

    git remote set-url origin https://github.com/YOUR_GITHUB_USERNAME/dns-guardian.git
    git push -u origin main

### Normal Git commands after this point

You should rarely need these yourself because the coding agent should manage normal development Git operations. They are included for recovery/reference:

Check repository state:

    git status

See recent commits:

    git log --oneline -10

Get the latest remote information without changing your working files:

    git fetch origin

Update a clean local `main` branch from GitHub:

    git switch main
    git pull --ff-only origin main

Do not use `git reset --hard`, force-push, delete branches, or discard changes unless you deliberately intend to destroy local work.

## 5. Do not choose the final open-source license yet

The PRD intentionally leaves the license undecided. Before public release, decide whether GPLv3, another OSI-approved license, or a different licensing model best fits the business plan. Do not let a coding agent silently choose this legal/business decision.

## 6. Open the repository in Copilot Code

Connect Copilot Code to this GitHub repository or open the local repository folder.

Give Copilot this initial assignment:

    You are the lead engineering orchestrator for DNS Guardian.

    Read PRD.md, AGENTS.md, AUTONOMOUS-DEVELOPMENT.md,
    docs/product-decisions.md, docs/architecture.md,
    docs/security-model.md, docs/testing.md, and
    .github/copilot-instructions.md before changing the repository.

    Follow the PRD as authoritative product behavior and follow
    AUTONOMOUS-DEVELOPMENT.md as the execution contract.

    Begin at Milestone 0. Break the work into implementation tasks yourself.
    Continue autonomously through build, tests, documentation, packaging,
    and CI failures. Do not ask me routine implementation questions.

    Escalate only for a condition explicitly listed in
    AUTONOMOUS-DEVELOPMENT.md.

    The target handoff is an installable Windows test package with passing
    CI, test results, installation instructions, and known limitations.

    Start with Milestone 0 platform feasibility. Do not weaken the PRD to
    make implementation easier.

## 7. What Copilot should do without you

Copilot should be allowed to:

- scaffold the solution;
- research/validate Windows APIs against current official documentation;
- implement features;
- create branches and commits;
- add and repair tests;
- diagnose normal compilation failures;
- maintain documentation;
- create CI workflows;
- build packages;
- iterate on ordinary engineering failures.

You should not need to decide variable names, classes, ordinary packages, debounce implementation, test mechanics, minor UI implementation details, or routine compiler fixes.

## 8. What should cause Copilot to stop and ask you

Copilot should escalate only when a decision would materially change the product or its trust model, including:

- the PRD must change;
- Microsoft Store requirements conflict with the architecture;
- persistent administrative privilege would be required;
- a DNS proxy, VPN, packet driver, telemetry, or cloud service would be required;
- privacy promises cannot be met;
- safe rollback cannot be achieved;
- a required Windows capability proves unavailable;
- reliable DNS-change process attribution requires invasive auditing;
- a licensing/business decision is required;
- two viable choices create materially different user-facing behavior.

## 9. CI and installable artifacts

The repository should ultimately have a Windows GitHub Actions workflow that builds and tests the solution and produces an installable test artifact.

Microsoft Store signing credentials or production certificates are NOT required for early engineering work. Use an appropriate test-signing approach when needed for installable development builds, and never commit private signing material.

When credentials/secrets become necessary, store them using an appropriate repository secret mechanism rather than in source control.

## 10. Your first hands-on checkpoint

Do not consider the project ready for your testing just because the source compiles.

Ask Copilot to hand it back only when it can provide:

- an installable Windows package;
- all required automated checks passing;
- a clear build/version identifier;
- installation instructions;
- uninstall/recovery instructions;
- test results;
- known limitations;
- a short acceptance-test checklist.

At that point, install it on a noncritical Windows test PC first.

## 11. First manual acceptance pass

At minimum, manually exercise:

1. Start with normal home Internet access.
2. Confirm the app's four-state model is understandable.
3. Inspect current DNS without changing it.
4. Enable the approved Quad9 profile.
5. Confirm UAC appears only for the mutation.
6. Confirm Windows Internet connectivity remains available.
7. Confirm DNS Guardian reports DNS Secured only after verification.
8. Manually change DNS in Windows and confirm drift is detected.
9. Switch Wi-Fi networks and confirm reevaluation occurs.
10. Disconnect the network and confirm No Internet.
11. Reconnect and confirm DNS is reevaluated.
12. Exercise VPN behavior if available.
13. Exercise captive/guest Wi-Fi when a suitable network is available.
14. Restore the previous DNS configuration.
15. Reboot and retest state detection.
16. Uninstall and verify networking remains usable.

Record failures as GitHub issues and assign them back to the coding agent rather than fixing them manually unless you want to.

## 12. Public release comes later

Do not make the first successful test build synonymous with public release. Before publishing broadly, complete the milestone requirements for threat modeling, security review, privacy review, final licensing, Store readiness, signing, accessibility, upgrade/uninstall testing, and release documentation.

Where each of these stands is written down in:

- `docs/threat-model.md` - threats, mitigations, and what is not yet tested;
- `docs/privacy.md` - the privacy review;
- `docs/releasing.md` - versions, test packages, the release process, upgrading, uninstalling and recovery;
- `docs/store-release.md` - Store preparation, including the question to send to Microsoft;
- `SECURITY.md`, `CONTRIBUTING.md`, `CODE_OF_CONDUCT.md` - the repository's public policies.
