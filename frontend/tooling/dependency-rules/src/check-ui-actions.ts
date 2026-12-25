import ts from "typescript";
import { existsSync, readFileSync, readdirSync, statSync } from "node:fs";
import { dirname, join, relative, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const __filename = fileURLToPath(import.meta.url);
const __dirname = dirname(__filename);
const DEFAULT_ROOT = resolve(__dirname, "../../..");
const MANIFEST_FILE_NAME = "ui-evidence.manifest.json";

export interface UiActionViolation {
  readonly code: "INVALID_MANIFEST" | "MISSING_SOURCE" | "DEAD_ENABLED_CONTROL";
  readonly message: string;
}

export interface UiActionsResult {
  readonly ok: boolean;
  readonly checkedSources: number;
  readonly violations: UiActionViolation[];
}

interface ManifestSurface {
  readonly surfaceId?: unknown;
  readonly pureEntry?: unknown;
  readonly coveredSources?: unknown;
}

interface ManifestFile {
  readonly surfaces?: unknown;
}

interface SourceModule {
  readonly filePath: string;
  readonly sourceFile: ts.SourceFile;
  readonly importedButtonNames: ReadonlySet<string>;
}

type ComponentFunction =
  ts.FunctionDeclaration | ts.FunctionExpression | ts.ArrowFunction;

interface ResolvedComponent {
  readonly module: SourceModule;
  readonly node: ComponentFunction;
}

function toRelative(rootDir: string, filePath: string): string {
  return relative(rootDir, filePath).replace(/\\/g, "/");
}

function readJson(filePath: string): unknown {
  return JSON.parse(readFileSync(filePath, "utf8"));
}

function walkDirectories(root: string): string[] {
  if (!existsSync(root)) return [];
  const directories = [root];
  for (const entry of readdirSync(root, { withFileTypes: true })) {
    if (!entry.isDirectory()) continue;
    if (
      entry.name.startsWith(".") ||
      entry.name === "node_modules" ||
      entry.name === "dist"
    )
      continue;
    directories.push(...walkDirectories(join(root, entry.name)));
  }
  return directories;
}

function findManifestPaths(rootDir: string): string[] {
  return [
    join(rootDir, "packages/ui/web"),
    join(rootDir, "packages/product"),
    join(rootDir, "packages/features"),
  ].flatMap((root) =>
    walkDirectories(root)
      .map((directory) => join(directory, "verification", MANIFEST_FILE_NAME))
      .filter((manifestPath) => existsSync(manifestPath)),
  );
}

function fileExists(filePath: string): boolean {
  try {
    return statSync(filePath).isFile();
  } catch {
    return false;
  }
}

function surfaceSources(
  rootDir: string,
  manifestPath: string,
  violations: UiActionViolation[],
): string[] {
  let manifest: ManifestFile;
  try {
    manifest = readJson(manifestPath) as ManifestFile;
  } catch (error) {
    violations.push({
      code: "INVALID_MANIFEST",
      message: `${toRelative(rootDir, manifestPath)} is not valid JSON: ${(error as Error).message}`,
    });
    return [];
  }

  if (!Array.isArray(manifest.surfaces)) {
    violations.push({
      code: "INVALID_MANIFEST",
      message: `${toRelative(rootDir, manifestPath)} must contain surfaces[]`,
    });
    return [];
  }

  const ownerRoot = dirname(dirname(manifestPath));
  const sources: string[] = [];
  for (const surface of manifest.surfaces as ManifestSurface[]) {
    const push = (relativePath: unknown, role: string): void => {
      if (
        typeof relativePath !== "string" ||
        relativePath.startsWith("/") ||
        relativePath.includes("..")
      ) {
        violations.push({
          code: "INVALID_MANIFEST",
          message: `${toRelative(rootDir, manifestPath)} surface ${String(surface.surfaceId)} has invalid ${role}`,
        });
        return;
      }
      const absPath = join(ownerRoot, relativePath);
      if (!fileExists(absPath)) {
        violations.push({
          code: "MISSING_SOURCE",
          message: `${toRelative(rootDir, manifestPath)} surface ${String(surface.surfaceId)} ${role} is missing: ${relativePath}`,
        });
        return;
      }
      sources.push(absPath);
    };
    push(surface.pureEntry, "pureEntry");
    if (Array.isArray(surface.coveredSources)) {
      for (const covered of surface.coveredSources) {
        push(covered, "coveredSource");
      }
    }
  }
  return sources;
}

function collectImportedButtonAliases(sourceFile: ts.SourceFile): Set<string> {
  const aliases = new Set<string>();
  for (const statement of sourceFile.statements) {
    if (!ts.isImportDeclaration(statement)) continue;
    if (!ts.isStringLiteral(statement.moduleSpecifier)) continue;
    if (!statement.moduleSpecifier.text.startsWith("@notrelix/ui-web"))
      continue;
    const clause = statement.importClause;
    if (!clause?.namedBindings || !ts.isNamedImports(clause.namedBindings))
      continue;
    for (const element of clause.namedBindings.elements) {
      const imported = element.propertyName?.text ?? element.name.text;
      if (imported === "Button") aliases.add(element.name.text);
    }
  }
  return aliases;
}

function attributeName(property: ts.JsxAttribute): string | undefined {
  return ts.isIdentifier(property.name) ? property.name.text : undefined;
}

function hasCallbackProp(attributes: ts.JsxAttributes): boolean {
  return attributes.properties.some((property) => {
    if (!ts.isJsxAttribute(property)) return false;
    const name = attributeName(property);
    return !!name && /^on[A-Z]/.test(name);
  });
}

function hasDisabledSemantics(attributes: ts.JsxAttributes): boolean {
  return attributes.properties.some((property) => {
    if (!ts.isJsxAttribute(property)) return false;
    const name = attributeName(property);
    return name === "disabled" || name === "aria-disabled";
  });
}

function hasLinkSemantics(attributes: ts.JsxAttributes): boolean {
  return attributes.properties.some((property) => {
    if (!ts.isJsxAttribute(property)) return false;
    const name = attributeName(property);
    return name === "asChild" || name === "href";
  });
}

function hasSubmitSemantics(attributes: ts.JsxAttributes): boolean {
  return attributes.properties.some((property) => {
    if (!ts.isJsxAttribute(property)) return false;
    const name = attributeName(property);
    if (name === "form") return true;
    if (name === "type") {
      const { initializer } = property;
      return (
        !!initializer &&
        ts.isStringLiteral(initializer) &&
        initializer.text === "submit"
      );
    }
    return false;
  });
}

function hasAsChild(attributes: ts.JsxAttributes): boolean {
  return attributes.properties.some(
    (property) =>
      ts.isJsxAttribute(property) && attributeName(property) === "asChild",
  );
}

function jsxTagName(tagName: ts.JsxTagNameExpression): string | undefined {
  if (ts.isIdentifier(tagName)) return tagName.text;
  return ts.isPropertyAccessExpression(tagName) ? tagName.name.text : undefined;
}

/**
 * An element that gives its only child the click: `*Trigger asChild` opens and `*Close asChild` closes, both by
 * merging their own handler into the child. Without `asChild` they render a button of their own and the child stays dead.
 */
function givesChildItsAction(container: ts.JsxOpeningElement): boolean {
  const name = jsxTagName(container.tagName);
  if (!name) return false;
  if (/(?:Trigger|Close)$/.test(name)) return hasAsChild(container.attributes);
  return /Menu$/.test(name);
}

/** Module lookups by relative import, read once each. Package imports are out of reach and resolve to nothing. */
class ModuleReader {
  private readonly modules = new Map<string, SourceModule>();

  read(filePath: string): SourceModule {
    const known = this.modules.get(filePath);
    if (known) return known;
    const sourceFile = ts.createSourceFile(
      filePath,
      readFileSync(filePath, "utf8"),
      ts.ScriptTarget.Latest,
      true,
      ts.ScriptKind.TSX,
    );
    const module: SourceModule = {
      filePath,
      sourceFile,
      importedButtonNames: collectImportedButtonAliases(sourceFile),
    };
    this.modules.set(filePath, module);
    return module;
  }

  /** The function behind a component name used in `module`: declared there, or imported by a relative path. */
  resolveComponent(
    module: SourceModule,
    name: string,
    visited: ReadonlySet<string> = new Set(),
  ): ResolvedComponent | undefined {
    const visit = `${module.filePath}#${name}`;
    if (visited.has(visit)) return undefined;
    const seen = new Set(visited).add(visit);

    for (const statement of module.sourceFile.statements) {
      const node = componentFunction(statement, name);
      if (node) return { module, node };
    }
    for (const statement of module.sourceFile.statements) {
      const bindings = ts.isImportDeclaration(statement)
        ? statement.importClause?.namedBindings
        : ts.isExportDeclaration(statement)
          ? statement.exportClause
          : undefined;
      const from =
        ts.isImportDeclaration(statement) || ts.isExportDeclaration(statement)
          ? this.resolveSpecifier(module.filePath, statement.moduleSpecifier)
          : undefined;
      if (!from) continue;
      if (
        bindings &&
        (ts.isNamedImports(bindings) || ts.isNamedExports(bindings))
      ) {
        for (const element of bindings.elements) {
          if (element.name.text !== name) continue;
          return this.resolveComponent(
            this.read(from),
            (element.propertyName ?? element.name).text,
            seen,
          );
        }
      } else if (ts.isExportDeclaration(statement) && !bindings) {
        const found = this.resolveComponent(this.read(from), name, seen);
        if (found) return found;
      }
    }
    return undefined;
  }

  private resolveSpecifier(
    fromFile: string,
    specifier: ts.Expression | undefined,
  ): string | undefined {
    if (!specifier || !ts.isStringLiteral(specifier)) return undefined;
    if (!specifier.text.startsWith(".")) return undefined;
    const base = resolve(dirname(fromFile), specifier.text);
    return [
      `${base}.tsx`,
      `${base}.ts`,
      join(base, "index.tsx"),
      join(base, "index.ts"),
    ].find(fileExists);
  }
}

/** The function of a component declared by `statement` under `name`, also inside `forwardRef(...)` or `memo(...)`. */
function componentFunction(
  statement: ts.Statement,
  name: string,
): ComponentFunction | undefined {
  if (ts.isFunctionDeclaration(statement)) {
    return statement.name?.text === name ? statement : undefined;
  }
  if (!ts.isVariableStatement(statement)) return undefined;
  for (const declaration of statement.declarationList.declarations) {
    if (!ts.isIdentifier(declaration.name) || declaration.name.text !== name)
      continue;
    let initializer = declaration.initializer;
    while (initializer && ts.isCallExpression(initializer)) {
      initializer = initializer.arguments[0];
    }
    return initializer &&
      (ts.isArrowFunction(initializer) || ts.isFunctionExpression(initializer))
      ? initializer
      : undefined;
  }
  return undefined;
}

/** Every read of the variable `name` under `scope`; declarations, property names and attribute names are not reads. */
function readsOf(scope: ts.Node, name: string): ts.Identifier[] {
  const reads: ts.Identifier[] = [];
  const visit = (node: ts.Node): void => {
    if (ts.isTypeNode(node)) return;
    if (ts.isIdentifier(node) && node.text === name) {
      const { parent } = node;
      const isName =
        (ts.isPropertyAccessExpression(parent) && parent.name === node) ||
        (ts.isJsxAttribute(parent) && parent.name === node) ||
        (ts.isPropertyAssignment(parent) && parent.name === node) ||
        ((ts.isVariableDeclaration(parent) ||
          ts.isParameter(parent) ||
          ts.isBindingElement(parent)) &&
          (parent.name === node ||
            (ts.isBindingElement(parent) && parent.propertyName === node)));
      if (!isName) reads.push(node);
      return;
    }
    ts.forEachChild(node, visit);
  };
  visit(scope);
  return reads;
}

function enclosingBlock(node: ts.Node): ts.Node {
  let current = node.parent;
  while (!ts.isBlock(current) && !ts.isSourceFile(current)) {
    current = current.parent;
  }
  return current;
}

/** The name the component's own parameter gives the prop `prop`, when it takes the props apart. */
function propVariable(
  component: ComponentFunction,
  prop: string,
): string | undefined {
  const pattern = component.parameters[0]?.name;
  if (!pattern || !ts.isObjectBindingPattern(pattern)) return undefined;
  for (const element of pattern.elements) {
    const key = element.propertyName ?? element.name;
    if (!ts.isIdentifier(key) || key.text !== prop) continue;
    return ts.isIdentifier(element.name) ? element.name.text : undefined;
  }
  return undefined;
}

/**
 * Whether `node` ends up as the child of an element that gives it its action (`givesChildItsAction`). It follows the
 * ways a trigger button is written here: directly inside the element, through a condition, kept in a `const`, and
 * passed as a prop to a component that puts it there. A value that is also rendered anywhere else does not count.
 */
function getsActionFromParent(
  reader: ModuleReader,
  module: SourceModule,
  node: ts.Node,
  depth = 0,
): boolean {
  if (depth > 5) return false;
  let child = node;
  let { parent } = node;
  while (
    ts.isParenthesizedExpression(parent) ||
    ts.isAsExpression(parent) ||
    (ts.isConditionalExpression(parent) && parent.condition !== child) ||
    (ts.isBinaryExpression(parent) && parent.right === child) ||
    (ts.isJsxExpression(parent) && !ts.isJsxAttribute(parent.parent))
  ) {
    child = parent;
    parent = parent.parent;
  }

  if (ts.isJsxElement(parent)) {
    return givesChildItsAction(parent.openingElement);
  }

  const allReadsGetIt = (
    owner: SourceModule,
    scope: ts.Node,
    name: string,
  ): boolean => {
    const reads = readsOf(scope, name);
    return (
      reads.length > 0 &&
      reads.every((read) =>
        getsActionFromParent(reader, owner, read, depth + 1),
      )
    );
  };

  if (ts.isVariableDeclaration(parent) && ts.isIdentifier(parent.name)) {
    return allReadsGetIt(module, enclosingBlock(parent), parent.name.text);
  }

  if (ts.isJsxExpression(parent) && ts.isJsxAttribute(parent.parent)) {
    const attribute = parent.parent;
    const tag = attribute.parent.parent.tagName;
    const prop = attributeName(attribute);
    if (!prop || !ts.isIdentifier(tag)) return false;
    const component = reader.resolveComponent(module, tag.text);
    const variable = component && propVariable(component.node, prop);
    return component?.node.body && variable
      ? allReadsGetIt(component.module, component.node.body, variable)
      : false;
  }

  return false;
}

/** The names a component's parameter gives the props it does not handle itself: `props`, or `...rest`. */
function callerPropNames(component: ComponentFunction): ReadonlySet<string> {
  const names = new Set<string>();
  const parameter = component.parameters[0]?.name;
  if (!parameter) return names;
  if (ts.isIdentifier(parameter)) names.add(parameter.text);
  if (ts.isObjectBindingPattern(parameter)) {
    for (const element of parameter.elements) {
      if (element.dotDotDotToken && ts.isIdentifier(element.name)) {
        names.add(element.name.text);
      }
    }
  }
  return names;
}

function spreadsCallerProps(
  attributes: ts.JsxAttributes,
  callerProps: ReadonlySet<string>,
): boolean {
  return attributes.properties.some(
    (property) =>
      ts.isJsxSpreadAttribute(property) &&
      ts.isIdentifier(property.expression) &&
      callerProps.has(property.expression.text),
  );
}

type Control = ts.JsxOpeningElement | ts.JsxSelfClosingElement;

/** The element's own attributes already say what it does, or that it does nothing now. */
function statesItsSemantics(attributes: ts.JsxAttributes): boolean {
  return (
    hasCallbackProp(attributes) ||
    hasDisabledSemantics(attributes) ||
    hasLinkSemantics(attributes) ||
    hasSubmitSemantics(attributes)
  );
}

class ActionChecker {
  private readonly forwarding = new Map<ComponentFunction, boolean>();

  constructor(
    private readonly rootDir: string,
    private readonly reader: ModuleReader,
  ) {}

  check(filePath: string): UiActionViolation[] {
    const module = this.reader.read(filePath);
    const violations: UiActionViolation[] = [];
    this.eachControl(module, module.sourceFile, (control) => {
      if (!this.isDead(module, control)) return;
      const { line } = module.sourceFile.getLineAndCharacterOfPosition(
        control.getStart(module.sourceFile),
      );
      violations.push({
        code: "DEAD_ENABLED_CONTROL",
        message: `${toRelative(this.rootDir, filePath)}:${line + 1} <${jsxTagName(control.tagName) ?? ""}> is enabled with no callback, submit, disabled, or link semantics`,
      });
    });
    return violations;
  }

  private eachControl(
    module: SourceModule,
    root: ts.Node,
    found: (control: Control) => void,
  ): void {
    const visit = (node: ts.Node): void => {
      if (
        (ts.isJsxOpeningElement(node) || ts.isJsxSelfClosingElement(node)) &&
        this.isControl(module, node)
      ) {
        found(node);
      }
      ts.forEachChild(node, visit);
    };
    visit(root);
  }

  private isControl(module: SourceModule, element: Control): boolean {
    const name = jsxTagName(element.tagName);
    if (!name) return false;
    if (name === "button" || module.importedButtonNames.has(name)) return true;
    if (!ts.isIdentifier(element.tagName) || !/^[A-Z]/.test(name)) return false;
    const component = this.reader.resolveComponent(module, name);
    return component ? this.forwardsItsAction(component) : false;
  }

  /**
   * A component whose button has no action of its own and hands the caller's props on (`<button {...props} />`)
   * cannot be judged where it is written. It counts as a button itself, so every place that uses it is judged.
   */
  private forwardsItsAction(component: ResolvedComponent): boolean {
    const known = this.forwarding.get(component.node);
    if (known !== undefined) return known;
    this.forwarding.set(component.node, false);
    let forwards = false;
    this.eachControl(component.module, component.node, (control) => {
      if (
        !statesItsSemantics(control.attributes) &&
        this.isForwardedToCaller(control)
      ) {
        forwards = true;
      }
    });
    this.forwarding.set(component.node, forwards);
    return forwards;
  }

  private isForwardedToCaller(control: Control): boolean {
    let current: ts.Node = control.parent;
    while (!ts.isSourceFile(current)) {
      if (
        ts.isFunctionDeclaration(current) ||
        ts.isFunctionExpression(current) ||
        ts.isArrowFunction(current)
      ) {
        return (
          isTopLevelComponent(current) &&
          spreadsCallerProps(control.attributes, callerPropNames(current))
        );
      }
      current = current.parent;
    }
    return false;
  }

  private isDead(module: SourceModule, control: Control): boolean {
    if (statesItsSemantics(control.attributes)) return false;
    if (this.isForwardedToCaller(control)) return false;
    const element = ts.isJsxOpeningElement(control) ? control.parent : control;
    return !getsActionFromParent(this.reader, module, element);
  }
}

/** Only a component the reader can find by name is judged at its call sites, so only that one may forward. */
function isTopLevelComponent(node: ComponentFunction): boolean {
  let current: ts.Node = node;
  while (!ts.isSourceFile(current.parent)) current = current.parent;
  if (ts.isFunctionDeclaration(current)) return current === node;
  if (!ts.isVariableStatement(current)) return false;
  return current.declarationList.declarations.some(
    (declaration) =>
      ts.isIdentifier(declaration.name) &&
      componentFunction(current as ts.Statement, declaration.name.text) ===
        node,
  );
}

export function checkUiActions(
  rootDir: string = DEFAULT_ROOT,
): UiActionsResult {
  const violations: UiActionViolation[] = [];
  const manifestPaths = findManifestPaths(rootDir);
  const allSources = new Set<string>();

  for (const manifestPath of manifestPaths) {
    for (const source of surfaceSources(rootDir, manifestPath, violations)) {
      allSources.add(source);
    }
  }

  const checker = new ActionChecker(rootDir, new ModuleReader());
  for (const sourcePath of allSources) {
    if (fileExists(sourcePath)) violations.push(...checker.check(sourcePath));
  }

  return {
    ok: violations.length === 0,
    checkedSources: allSources.size,
    violations,
  };
}

if (process.argv[1]?.endsWith("check-ui-actions.ts")) {
  const result = checkUiActions(resolve(process.cwd()));
  if (!result.ok) {
    for (const violation of result.violations) {
      console.error(`[UI_ACTIONS_${violation.code}] ${violation.message}`);
    }
    process.exitCode = 1;
  } else {
    console.log(
      `UI actions check valid: ${result.checkedSources} registered sources.`,
    );
  }
}
