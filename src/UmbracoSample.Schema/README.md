# Shared schema

The uSync files for the schema every host imports: content, element, media and member types, data types, relation types, templates and languages (ADR 0025).
Each host imports this folder first and its own `uSync/v17` folder (content and media only) after it.

Edit these files only through the back office under `make schema`, which writes saves here.
Under `make run` the shared types are locked, so a save there is refused.
A policy test (`SharedSchemaPolicyTests`) fails if schema appears in a host's folder, if a host stops publishing this folder, or if anything here names a host.

This folder has no project file.
A host's project file publishes it as `uSync/Root/`, and its Dockerfile copies it into the image build.
