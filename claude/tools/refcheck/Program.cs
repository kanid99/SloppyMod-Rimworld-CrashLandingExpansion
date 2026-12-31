using System;using System.Collections.Generic;using System.Linq;using Mono.Cecil;
class P{static Dictionary<string,TypeDefinition> T=new Dictionary<string,TypeDefinition>();
static void Add(TypeDefinition t){T[t.FullName]=t;foreach(var n in t.NestedTypes)Add(n);}
static string Sig(string s){return System.Text.RegularExpressions.Regex.Replace(s,@"!!?\d+|\s","");}
static void Main(string[] a){foreach(var f in new[]{"Assembly-CSharp.dll","UnityStubs.dll"})foreach(var t in AssemblyDefinition.ReadAssembly(a[1]+"/"+f).MainModule.Types)Add(t);
var m=AssemblyDefinition.ReadAssembly(a[0]).MainModule;int n=0,bad=0;
foreach(var r in m.GetTypeReferences()){string s=r.Scope.Name;if(!(s.StartsWith("Assembly-CSharp")||s.StartsWith("UnityEngine")))continue;n++;if(!T.ContainsKey(r.FullName)){bad++;Console.WriteLine("TYPE "+r.FullName);}}
foreach(var r in m.GetMemberReferences()){var d=r.DeclaringType.GetElementType();string s=d.Scope.Name;if(!(s.StartsWith("Assembly-CSharp")||s.StartsWith("UnityEngine")))continue;n++;
TypeDefinition t;bool ok=false;if(!T.TryGetValue(d.FullName,out t))continue;
while(t!=null&&!ok){var mr=r as MethodReference;if(mr!=null)ok=t.Methods.Any(x=>x.Name==mr.Name&&x.Parameters.Count==mr.Parameters.Count&&x.IsStatic!=mr.HasThis&&x.ReturnType.FullName==mr.ReturnType.FullName&&x.Parameters.Zip(mr.Parameters,(p,q)=>(p.ParameterType.FullName==q.ParameterType.FullName||p.ParameterType.FullName.Contains("!")||q.ParameterType.FullName.Contains("!")||p.ParameterType.ContainsGenericParameter)).All(z=>z)||x.Name==mr.Name&&x.ReturnType.ContainsGenericParameter&&x.Parameters.Count==mr.Parameters.Count);
else ok=t.Fields.Any(x=>x.Name==r.Name&&x.FieldType.FullName==((FieldReference)r).FieldType.FullName);
if(t.BaseType==null||!T.TryGetValue(t.BaseType.GetElementType().FullName,out t)){if(!ok&&t!=null)t=null;break;}}
if(!ok&&r.DeclaringType.IsArray)ok=true;if(!ok){bad++;Console.WriteLine("MEMBER "+r.FullName);}}
Console.WriteLine(n+" checked, "+bad+" different");}}
