using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace SlotDeskTest
{
    internal static class ProbeStub
    {
        static readonly JavaScriptSerializer Wire = new JavaScriptSerializer();
        static void Emit(object item) { Console.WriteLine(Wire.Serialize(item)); }
        static Map Next(string method)
        {
            var message = Wire.Deserialize<Map>(Console.ReadLine());
            if ((string)message["method"] != method) throw new InvalidDataException();
            return message;
        }
        static void Notify(string method, object args) { Emit(new {method, @params = args}); }
        static void Item(string type, string text, string phase)
        {
            Notify("item/completed", new {threadId="t", turnId="u", item=new {id="i", type, text, phase}});
        }
        static void Route(string threadId, string turnId, string fromModel, string toModel)
        {
            Notify("model/rerouted", new {threadId, turnId, fromModel, toModel, reason="highRiskCyberActivity"});
        }
        static int Main()
        {
            try
            {
                Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
                string test = new DirectoryInfo(Environment.CurrentDirectory).Name;
                Emit(new {id=Next("initialize")["id"], result=new {codexHome=Environment.CurrentDirectory}});
                Next("initialized");
                var start = Wire.Deserialize<Map>(Console.ReadLine());
                bool full = (string)start["method"]=="account/read";
                if(full)
                {
                    Emit(new {id=start["id"],result=new {account=new {type="chatgpt",planType="plus",email="sim@example.invalid"},userId="user0"}});
                    start=Next("thread/start");
                }
                if ((string)start["method"]!="thread/start") return 1;
                var p = (Map)start["params"];
                var config = (Map)p["config"];
                if (!((bool)p["ephemeral"]) || (string)p["approvalPolicy"] != "never"
                    || (string)p["sandbox"] != "read-only" || (string)config["web_search"] != "disabled"
                    || (int)config["project_doc_max_bytes"] != 0 || (bool)((Map)config["features"])["shell_tool"])
                    return 1;
                Emit(new {id=start["id"], result=new {
                    model=test=="unknown" ? null : "requested", reasoningEffort=test=="unknown" ? null : "high",
                    thread=new {id="t", ephemeral=test!="persistent"}, approvalPolicy="never",
                    sandbox=new {type="readOnly", networkAccess=test=="network"},
                    instructionSources=test=="sources" ? new[]{"AGENTS.md"} : new string[0],
                    cwd=test=="directory" ? Environment.CurrentDirectory : p["cwd"]
                }});
                var call = Next("turn/start");
                var args = (Map)call["params"];
                var policy = (Map)args["sandboxPolicy"];
                var input = (Map)((IList)args["input"])[0];
                if ((string)args["threadId"] != "t" || (string)args["approvalPolicy"] != "never"
                    || (string)policy["type"] != "readOnly" || (bool)policy["networkAccess"]
                    || (string)input["type"] != "text" || (!full && (string)input["text"] != "测试\n仅回答 OK")) return 2;
                if(full)
                {
                    string task=(string)input["text"];
                    bool quiz=task.Contains("q8") && task.Contains("q1");
                    if(!quiz && !task.StartsWith("仅回复 OK")) return 3;
                    Emit(new {id=call["id"],result=new {turn=new {id="u",status="inProgress",items=new object[0]}}});
                    if(!quiz) Route("t","u","requested","demo-route");
                    string answer=quiz ? Wire.Serialize(new {q1=93,q2="ACBED",q3=18,q4="DcAb",q5=14,q6=48,q7="EDB",q8="A|I|M!"}) : "OK";
                    Item("agentMessage",answer,"final_answer");
                    Notify("turn/completed",new {threadId="t",turn=new {id="u",status="completed",items=new object[0]}});
                    return 0;
                }
                if (test=="rpc-error") { Emit(new {id=call["id"], error=new {message="SENSITIVE"}}); return 0; }
                Route("t","other","ignore","ignore");
                Route("other","u","ignore","ignore");
                if (test=="early" || test=="last") Route("t","u","requested","early");
                if (test=="early") Item("agentMessage","OK","final_answer");
                if (test=="early-tool") Item("dynamicToolCall","SENSITIVE",null);
                Emit(new {id=call["id"], result=new {turn=new {id="u", items=new object[0], status="inProgress"}}});
                if (test=="cancel") { Console.ReadLine(); return 0; }
                if (test=="bad-json") { Console.WriteLine("{SENSITIVE"); return 0; }
                if (test=="error") Notify("error",new {threadId="t",turnId="u",error=new {message="SENSITIVE"}});
                if (test=="request") Emit(new {id=23,method="item/tool/call",@params=new {threadId="t",turnId="u"}});
                if (test=="tool") Notify("item/started",new {threadId="t",turnId="u",item=new {type="commandExecution"}});
                if (test=="refusal") Item("refusal","SENSITIVE",null);
                if (test=="moderated") Notify("item/completed",new {threadId="t",turnId="u",item=new {
                    type="agentMessage", text="SENSITIVE", moderation=new {moderated=true}
                }});
                if (test=="last") Route("t","u","middle","last");
                Route("t","u","missing",null);
                Route("t","other","ignore","ignore");
                Route("other","u","ignore","ignore");
                Route(null,"u","ignore","ignore");
                Route("t",null,"ignore","ignore");
                Notify("turn/completed",new {threadId="t",turn=new {id="other",status="failed"}});
                Notify("item/completed",new {threadId="t",turnId="other",item=new {type="webSearch"}});
                if (test!="early" && test!="empty" && test!="snapshot")
                {
                    Item("agentMessage","SENSITIVE","commentary");
                    Item("agentMessage","first",null);
                    Item("agentMessage","OK","final_answer");
                }
                string status = test=="interrupted" || test=="failed" ? test : "completed";
                object[] items = new object[0];
                if (test=="snapshot") items = new object[]{new {type="agentMessage",text="OK"}};
                if (test=="snapshot-tool") items = new object[]{new {type="mcpToolCall"}};
                Notify("turn/completed",new {threadId="t",turn=new {id="u",status,items}});
                return 0;
            }
            catch (Exception) { return 3; }
        }
    }
}
