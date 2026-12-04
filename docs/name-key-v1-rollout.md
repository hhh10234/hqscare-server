# NameKeyV1 verification and rollback

The internal producer behind `NormalizedNameKey.Encode` uses UCD 15.1.0 to derive persisted-key bytes. It does not serve display, search, general name validation, or identity. The contract version describes byte semantics, not the .NET patch or an app release number. Do not change the tables or transformations in place after keys have been persisted.

## Verify the tables offline

Use the approved local copies of `UnicodeData.txt` and `DerivedNormalizationProps.txt` and the [manifest](../tools/NameKeyV1Generator/ucd-15.1.0.manifest.json). The standalone generator requires only the .NET 10 SDK/runtime; it is not part of the backend build. Restore the tool using a local-only source, build with restore disabled, then pass the path to its DLL and the UCD directory to [Verify-Reproducibility.ps1](../tools/NameKeyV1Generator/Verify-Reproducibility.ps1). The verifier generates twice into a temporary directory, checks the manifest hash and compares with the checked-out table. It accepts the repository's CRLF checkout conversion by comparing the checked-out source as LF; the two generated files themselves must be byte-identical. A BOM or any other difference fails the comparison.

The runtime tables are derived data; the raw inputs and the independent `NormalizationTest.txt` oracle must not enter backend output. Keep [THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md) with distributions containing the tables, including rollback artifacts.

## Qualify a rollback artifact before Enforce

1. Record the active key contract, generated-table hash and deployed application artifact identity. Do not infer the contract from a tag or label alone.
2. Run the unchanged key fixture and the pinned independent NFC and key-byte corpus against the candidate rollback artifact itself. Compare exact bytes and rejection outcomes with the active producer on the supported platforms. Keep the candidate's artifact identity and test evidence together.
3. Before enabling writes, prove the rollback artifact reads and writes keys for the active contract in all five scopes, including insert, rename and conflict handling. A rollback writer lacking the active producer, relying on host globalization, or not maintaining the persisted key is incompatible, even if it can start.
4. If compatibility is unknown or fails, keep incompatible writers fenced. A different key contract requires a separately approved rollout and reconciliation; never mix contracts in the same active index.

The current slice verifies the producer only. It does not wire a writer, approve schema changes, enable Enforce, or qualify any rollback deployment.
