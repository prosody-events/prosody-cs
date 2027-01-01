object a=new(), b=new();
var box=new Box();
var gate=new Barrier(2);
void Worker(object first,object second){
 if(args[0]=="dead"){
  lock(first){ gate.SignalAndWait(); lock(second) Console.WriteLine("unexpected"); }
 }else{
 gate.SignalAndWait();
 for(int i=0;i<10000;i++){
 if(args[0]=="safe"){lock(a) box.Value++;}
 else box.Value++;
 }
 }
}
var x=new Thread(()=>Worker(a,b));
var y=new Thread(()=>Worker(b,a));
x.Start(); y.Start(); x.Join(); y.Join();
Console.WriteLine(box.Value);
class Box { public int Value; }
