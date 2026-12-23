using System.Text.Json.Nodes;

namespace Voucha.Client.Core.Diagnostics;

// Portable report persistence for the DEBUG-only app audit adapter.
// Records dispatch and fixture persistence, not assistive-technology delivery.
public sealed class CatalystGuiAuditStore
{
  private readonly object gate = new();
  private readonly string path;
  private readonly JsonObject report;
  private int activationId;

  private CatalystGuiAuditStore(string path, JsonObject initialPreferences)
  {
    this.path = path;
    report = new JsonObject
    {
      ["schemaVersion"] = 5,
      ["controls"] = null,
      ["notificationRouteActive"] = false,
      ["initialPreferences"] = initialPreferences.DeepClone(),
      ["patches"] = new JsonArray(),
      ["activations"] = new JsonArray(),
      ["accessibilityDispatches"] = new JsonArray(),
      ["pickerEvents"] = new JsonArray(),
    };
    Write();
  }

  public static CatalystGuiAuditStore? Create(bool fixtureMode, string? resultPath, JsonObject preferences)
  {
    if (!fixtureMode || string.IsNullOrEmpty(resultPath)) return null;
    ArgumentNullException.ThrowIfNull(preferences);
    if (!Path.IsPathFullyQualified(resultPath)) throw new ArgumentException("An absolute GUI result path is required.", nameof(resultPath));
    return new CatalystGuiAuditStore(resultPath + ".app.json", preferences);
  }

  public void Patch(JsonObject patch, JsonObject before, JsonObject after)
  {
    ArgumentNullException.ThrowIfNull(patch);
    ArgumentNullException.ThrowIfNull(before);
    ArgumentNullException.ThrowIfNull(after);
    lock (gate)
    {
      var fields = new JsonArray();
      foreach (var field in patch) fields.Add(field.Key);
      var patches = report["patches"]!.AsArray();
      patches.Add(new JsonObject
      {
        ["fields"] = fields,
        ["before"] = before.DeepClone(),
        ["after"] = after.DeepClone(),
      });
      var written = false;
      try
      {
        Write();
        written = true;
      }
      finally
      {
        if (!written) patches.RemoveAt(patches.Count - 1);
      }
    }
  }

  public void RecordControls(JsonObject controls)
  {
    ArgumentNullException.ThrowIfNull(controls);
    lock (gate)
    {
      var previous = report["controls"];
      report["controls"] = controls.DeepClone();
      try { Write(); }
      catch { report["controls"] = previous; throw; }
    }
  }

  public void Activate(string canonicalPath)
  {
    ArgumentNullException.ThrowIfNull(canonicalPath);
    lock (gate)
    {
      report["notificationRouteActive"] = true;
      activationId++;
      report["activations"]!.AsArray().Add(new JsonObject
      {
        ["activationId"] = activationId,
        ["canonicalPath"] = canonicalPath,
      });
      Write();
    }
  }

  public void Deactivate()
  {
    lock (gate)
    {
      if (!report["notificationRouteActive"]!.GetValue<bool>()) return;
      report["notificationRouteActive"] = false;
      var written = false;
      try
      {
        Write();
        written = true;
      }
      finally
      {
        if (!written) report["notificationRouteActive"] = true;
      }
    }
  }

  public void Dispatch(JsonObject entry)
  {
    ArgumentNullException.ThrowIfNull(entry);
    lock (gate)
    {
      entry["activationId"] = activationId;
      report["accessibilityDispatches"]!.AsArray().Add(entry);
      Write();
    }
  }

  // Separates a lost picker gesture from a commit that sent no PATCH.
  public void PickerEvent(string field, string kind, string? value)
  {
    ArgumentNullException.ThrowIfNull(field);
    ArgumentNullException.ThrowIfNull(kind);
    lock (gate)
    {
      var events = report["pickerEvents"]!.AsArray();
      events.Add(new JsonObject { ["field"] = field, ["kind"] = kind, ["value"] = value });
      var written = false;
      try
      {
        Write();
        written = true;
      }
      finally
      {
        if (!written) events.RemoveAt(events.Count - 1);
      }
    }
  }

  private void Write()
  {
    var temporary = path + ".tmp";
    try
    {
      File.WriteAllText(temporary, report.ToJsonString());
      File.Move(temporary, path, overwrite: true);
    }
    finally
    {
      if (File.Exists(temporary)) File.Delete(temporary);
    }
  }
}
