# Phase 4: AI

**One interface, three providers** (`Services/Ai.cs`): Claude (official SDK), Ollama (local), and a mock that
needs no key and sends nothing anywhere.

**A draft, never a decision.** Every answer is stored as a draft with model, prompt version and user. A person
accepts, edits or rejects it. Applying a draft can never set a compliance status.

**Untrusted data.** Instructions and uploaded material travel separately, and the model is told that the
material is data. The answer must match a JSON schema.

**Retrieval** (`Services/Search.cs`) filters by organization and permissions before anything reaches a model.

**Limits.** Each organization has a monthly token limit and can turn AI off.

Check it: `ProviderAndImporterTests.cs` shows the exact request sent. No test calls a real model.
