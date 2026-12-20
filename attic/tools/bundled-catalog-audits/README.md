# Retired bundled catalog audits

These Python tools and their paired tests depended on the former checked-in
bundled catalog or a generator that read it. The archived copies preserve the
original code. To replay an audit, use a checkout with the catalog and
generated profiles that match its recorded evidence.

- Train, economy and workflow delivery audits, alongside the separately
  archived [city](../city-delivery-audit/) and [station](../station-delivery-audit/) audits
- BGM delivery, registered-contribution closure, optional-content preparation,
  city fixture art, P0 rail-geometry gallery, and ExAV integration audits
- Legacy import sample measurements and identity-index generation
- Balance-sheet and integrated economy predictions
- Railway accessory and stock registration reviews
- City and station capacity summaries

The [parity records](../../../doc/parity/README.md) remain available to their
consumers. For current plugin validation, use `deno task --cwd web check:content`.
The .NET capacity probes get the hash from the prepared catalog used at runtime.
