# In issue 255 the implement step added the critique's suggested sentence in front of the claim it was meant to replace, so the Print section of docs/themes.md now contradicts itself; the review flagged it only as a Consider and shipped.
Kind: factory
Source: https://github.com/JDetmar/umbraco-sample/issues/255 ; docs/themes.md (Print section, the "Dark bands print as body text" bullet, about line 245); .factory/run/critique.md (Consider 1), answers.md ("Consider 1 ... done"), review.md (Consider, ES-037); steps implement_test.implement, implement_test.review.review

- The critique suggested that the sentence after the print token list say "Dark bands use colour tokens that the print rule maps to the page background and body text". That replaced the old rule that a dark band must use the inverse tokens, which no longer holds now that the key figures have their own print mappings.
- The implement step kept the old clause and joined the two with a colon. The line now reads: "Dark bands use colour tokens that the print rule maps to the page background and body text: a theme's dark band must therefore use the inverse tokens, as every `theme.css` band does, for print to turn it light." answers.md marked Consider 1 "done".
- The review saw the contradiction but filed it as a non-blocking Consider and gave `VERDICT: ship`. Nothing after `ship_it` fixes a review Consider, so unless the PR step does, the stale clause reaches `main`.
- What a later run should do:
  - When applying a suggested rewording, find the claim it corrects (grep the doc for the old wording) and delete or rewrite it. Don't add the new text beside it.
  - Before marking a docs Consider done, reread the whole paragraph.
  - If this clause is still in docs/themes.md, cut the sentence after "page background and body text", or limit it to the notice and footer bands in `theme.css`.
- Cost for scale, from usage.md: the implement session was 7.5 min and $1.11 (claude-opus-5-5), the review was 1.8 min (codex gpt-6.2-sol, 631,335 input). It was a one-line fix that one more line of checking in the implement step would have caught.
