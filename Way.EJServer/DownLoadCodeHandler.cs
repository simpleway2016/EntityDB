using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Way.EntityDB.Design.Services;
using Way.Lib.ScriptRemoting;

namespace Way.EJServer
{
    class DownLoadCodeHandler : Way.Lib.ScriptRemoting.ICustomHttpHandler
    {
        public void Handle(string originalUrl, HttpConnectInformation connectInfo, ref bool handled)
        {
            if (originalUrl.Contains("/DownloadDatabaseCode.aspx") == false)
                return;
            handled = true;
            try
            {
                if (connectInfo.Session["user"] == null )
                    throw new Exception("not arrow");

                int databaseid = Convert.ToInt32(connectInfo.Request.Query["databaseid"]);
                using (EJDB db = new EJDB())
                {

                    var database = db.Databases.FirstOrDefault(m => m.id == databaseid);
                    if (database.dllPath == null || database.dllPath.StartsWith("{") == false)
                    {
                        database.dllPath = Newtonsoft.Json.JsonConvert.SerializeObject(new
                        {
                            db = connectInfo.Request.Query["filepath"],
                            simple = "",
                        });
                    }
                    else
                    {
                        var json = (Newtonsoft.Json.Linq.JToken)Newtonsoft.Json.JsonConvert.DeserializeObject(database.dllPath);
                        json["db"] = connectInfo.Request.Query["filepath"];
                        database.dllPath = json.ToString();
                    }
                    db.Update(database);

                    var tables = db.DBTable.Where(m => m.DatabaseID == databaseid).ToList();
                    ICodeBuilder codeBuilder = new CodeBuilder();
                    var columnToLower = !database.NameSpace.Contains("$not lower$");
                    if (connectInfo.Request.Query.ContainsKey("namespace"))
                    {
                        database.NameSpace = connectInfo.Request.Query["namespace"];
                    }
                  
                    NamespaceCode namespaceCode = new NamespaceCode(database.NameSpace);
                    NamespaceCode namespaceCode2 = new NamespaceCode(database.NameSpace + ".DB");
                    namespaceCode.AddUsing("System");
                    namespaceCode.AddUsing("Microsoft.EntityFrameworkCore");
                    namespaceCode.AddUsing("System.Collections.Generic");
                    namespaceCode.AddUsing("System.ComponentModel");
                    namespaceCode.AddUsing("System.Data");
                    namespaceCode.AddUsing("System.Linq");
                    namespaceCode.AddUsing("System.Text");
                    namespaceCode.AddUsing("System.ComponentModel.DataAnnotations");
                    namespaceCode.AddUsing("System.ComponentModel.DataAnnotations.Schema");
                    namespaceCode.AddUsing("Way.EntityDB.Attributes");
                    namespaceCode.AddUsing("System.Diagnostics.CodeAnalysis");
                    namespaceCode.AddBeforeCode("");
                    try
                    {
                        codeBuilder.BuilderDB(db, database, namespaceCode2, tables);
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException($"生成数据库 {database.Name} 的模型失败：{ex.GetBaseException().Message}", ex);
                    }

                    List<string> foreignKeys = new List<string>();
                    foreach (var table in tables)
                    {
                        try
                        {
                            codeBuilder.BuildTable(db, columnToLower, namespaceCode, table, foreignKeys);
                        }
                        catch (Exception ex)
                        {
                            throw new InvalidOperationException($"生成表 {table.Name} 的模型失败：{ex.GetBaseException().Message}", ex);
                        }
                    }

                    string code = namespaceCode.Build() + "\r\n" + namespaceCode2.Build();
                    byte[] bs = System.Text.Encoding.UTF8.GetBytes(code);
                    var bw = new System.IO.BinaryWriter(connectInfo.Response);
                    bw.Write("start");
                    bw.Write(1);
                    bw.Write("code.cs");
                    bw.Write(bs.Length);
                    bw.Write(bs);

                    bw.Write(":end");
                }
            }
            catch(Exception ex)
            {
                new System.IO.BinaryWriter(connectInfo.Response).Write(ex.Message);
            }
        }
    }
}
