// Turns one line of an AI's own JSON output into the few things Aya cares about.

use serde_json::Value;

#[derive(Debug, PartialEq)]
pub enum BrainEvent {
    Conversation(String),
    Tool(String),
    Text(String),
    Answer { text: String, failed: bool },
}

use BrainEvent::{Answer, Conversation, Text, Tool};

fn text_of(value: &Value) -> String {
    value.as_str().unwrap_or("").trim().to_string()
}

pub fn read(brain: &str, line: &Value) -> Vec<BrainEvent> {
    match brain {
        "claude" => claude(line),
        "codex" => codex(line),
        "opencode" => opencode(line),
        "antigravity" => antigravity(line),
        _ => api(line),
    }
}

fn claude(line: &Value) -> Vec<BrainEvent> {
    let conversation = || line["session_id"].as_str().map(|id| Conversation(id.into()));
    match line["type"].as_str() {
        Some("system") => conversation().into_iter().collect(),
        Some("assistant") => line["message"]["content"]
            .as_array()
            .into_iter()
            .flatten()
            .filter_map(|part| match part["type"].as_str() {
                Some("tool_use") => Some(Tool(text_of(&part["name"]))),
                Some("text") => Some(Text(text_of(&part["text"]))),
                _ => None,
            })
            .collect(),
        Some("result") => {
            let answer = Answer { text: text_of(&line["result"]), failed: line["is_error"].as_bool().unwrap_or(false) };
            conversation().into_iter().chain([answer]).collect()
        }
        _ => vec![],
    }
}

// Codex sends its answer as a message and then says the turn is over; the message counts as text
// until then, because it can also speak between two steps.
fn codex(line: &Value) -> Vec<BrainEvent> {
    match line["type"].as_str() {
        Some("thread.started") => vec![Conversation(text_of(&line["thread_id"]))],
        Some("item.started") if line["item"]["type"] == "mcp_tool_call" => vec![Tool(text_of(&line["item"]["tool"]))],
        Some("item.completed") if line["item"]["type"] == "agent_message" => vec![Text(text_of(&line["item"]["text"]))],
        Some("turn.completed") => vec![Answer { text: String::new(), failed: false }],
        Some("turn.failed") => vec![Answer { text: text_of(&line["error"]["message"]), failed: true }],
        _ => vec![],
    }
}

fn opencode(line: &Value) -> Vec<BrainEvent> {
    let part = &line["part"];
    let event = match line["type"].as_str() {
        Some("tool_use") => Tool(opencode_tool(part)),
        Some("text") => Text(text_of(&part["text"])),
        Some("step_finish") if part["reason"] == "stop" => Answer { text: String::new(), failed: false },
        Some("error") => {
            let error = &line["error"];
            let text = [&error["data"]["message"], &error["message"], &error["name"]].into_iter().map(text_of).find(|text| !text.is_empty());
            Answer { text: text.unwrap_or_else(|| "OpenCode failed.".into()), failed: true }
        }
        _ => return vec![],
    };
    let conversation = line["sessionID"].as_str().map(|id| Conversation(id.into()));
    conversation.into_iter().chain([event]).collect()
}

// OpenCode calls Aya from a small script of its own: "tools.aya.run({...})".
fn opencode_tool(part: &Value) -> String {
    let code = part["state"]["input"]["code"].as_str().unwrap_or("");
    ["remember", "recall", "forget", "run"]
        .into_iter()
        .find(|tool| code.contains(&format!("aya.{tool}")))
        .map(String::from)
        .unwrap_or_else(|| if part["tool"] == "execute" { "ToolSearch".into() } else { text_of(&part["tool"]) })
}

fn antigravity(line: &Value) -> Vec<BrainEvent> {
    if line["event"] == "result" {
        let result = &line["result"];
        let failed = result["status"] != "SUCCESS";
        let text = if failed && text_of(&result["response"]).is_empty() { text_of(&result["error"]) } else { text_of(&result["response"]) };
        return vec![Conversation(text_of(&result["conversation_id"])), Answer { text, failed }];
    }
    let step = &line["step_update"];
    if step["step_type"] == "tool" && step["state"] == "ACTIVE" {
        let tool = &step["tool_info"]["parameters"]["ToolName"];
        return vec![Tool(tool.as_str().unwrap_or("ToolSearch").into())];
    }
    vec![]
}

// ApiAgent.cs already speaks our own format.
fn api(line: &Value) -> Vec<BrainEvent> {
    match line["kind"].as_str() {
        Some("tool") => vec![Tool(text_of(&line["name"]))],
        Some("result") => vec![Answer { text: text_of(&line["text"]), failed: line["error"].as_bool().unwrap_or(false) }],
        _ => vec![],
    }
}

pub fn is_usage_limit(error: &str) -> bool {
    let error = error.to_lowercase();
    let mentions = |words: &[&str]| words.iter().any(|word| error.contains(word));
    (error.contains("limit") && mentions(&["usage", "rate", "reached", "hit", "exceeded", "resets"]))
        || mentions(&["quota", "429", "too many requests", "insufficient credit", "out of credit", "insufficient balance", "resource_exhausted"])
}

#[cfg(test)]
mod tests {
    use super::*;
    use serde_json::json;

    #[test]
    fn reads_every_ai() {
        assert_eq!(
            read("claude", &json!({ "type": "result", "session_id": "s", "result": "Hi", "is_error": false })),
            [Conversation("s".into()), Answer { text: "Hi".into(), failed: false }]
        );
        assert_eq!(
            read("codex", &json!({ "type": "item.started", "item": { "type": "mcp_tool_call", "server": "aya", "tool": "recall" } })),
            [Tool("recall".into())]
        );
        assert_eq!(
            read("opencode", &json!({ "type": "tool_use", "sessionID": "s", "part": { "tool": "execute", "state": { "input": { "code": "await tools.aya.run({})" } } } })),
            [Conversation("s".into()), Tool("run".into())]
        );
        assert_eq!(
            read("antigravity", &json!({ "event": "result", "result": { "conversation_id": "c", "status": "SUCCESS", "response": "Hi\n" } })),
            [Conversation("c".into()), Answer { text: "Hi".into(), failed: false }]
        );
        assert_eq!(read("api:x", &json!({ "kind": "tool", "name": "run" })), [Tool("run".into())]);
    }

    #[test]
    fn knows_a_usage_limit_from_other_errors() {
        assert!(is_usage_limit("You've hit your limit · resets 3pm"));
        assert!(is_usage_limit("Error 429: quota exceeded"));
        assert!(!is_usage_limit("Could not find the file"));
        assert!(!is_usage_limit("The time limit is 60 seconds"));
    }
}
