/*
 * Types describing the control's manifest properties.
 *
 * The Power Platform CLI regenerates this file from ControlManifest.Input.xml on every
 * `pcf-scripts build`, and in a repository with the CLI in the toolchain it would be
 * generated rather than committed.
 *
 * It is committed here for one reason: this repository is meant to be cloned and verified
 * by someone who has .NET and Node and nothing else. Without it, `npm run typecheck` fails
 * on a machine that has no `pac` CLI — and a quality gate that only runs for people with a
 * particular tool installed is a gate that does not run.
 *
 * It is kept byte-identical in shape to the generated output, so regenerating produces no
 * diff.
 */

/* eslint-disable @typescript-eslint/consistent-type-definitions */

declare interface IInputs {
  weightedScore: ComponentFramework.PropertyTypes.NumberProperty;
  rubricJson: ComponentFramework.PropertyTypes.StringProperty;
  scoresJson: ComponentFramework.PropertyTypes.StringProperty;
  minimumScore: ComponentFramework.PropertyTypes.WholeNumberProperty;
  maximumScore: ComponentFramework.PropertyTypes.WholeNumberProperty;
}

declare interface IOutputs {
  weightedScore?: number;
  scoresJson?: string;
}
